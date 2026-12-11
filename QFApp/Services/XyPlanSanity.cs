using System;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 「这个设置几乎算不出公式」预警 —— **纯估算，不改任何计算逻辑**。
///
/// 目的：窗口1/窗口7 的「级别 0（连续 N 期）」如果期望命中数远小于 1，用户会白等几分钟
/// （实测：肖位类 + 连错 300 期，48 参数 / 3 项，跑了 88 秒，0 条公式），
/// 所以在开跑之前按概率先算一次「大概能命中几条」，太少就提示用户改级别或降期数。
///
/// ── 期望值公式（以后核对就看这一段） ─────────────────────────────────────
///
///   候选公式数 C = C(参数数, 项数) × 数值个数
///      · 参数数 = 本次真正参与组合的参数个数（窗口1 界面参数池，或方案里的 1024 字节参数表）；
///      · 数值个数 = 取数值项（UseNumber）时，每条公式的常数档数。
///        源码 PoolFormulas：常数枚举 1..(该类模数-1)，所以 = modN-1（单特类 49 → 48，
///        肖位/生肖类 12 → 11，尾数类 10 → 9）；不取数值项时只有 1 档，按 1 算。
///
///   级别 0（连续 N 期，源码 BaseData.cpp:20174-20225 / W1Engine.Judge case 0）：
///      E = C × p^windowN
///      p = 单期通过率：
///         阶段=连准：p = 1/modN               （下期 7 个球里有一个等于算值）
///         阶段=连错：p = 1 - 1/modN
///      实测对照（.fan「查询分公式分49码排列模型」：级别0、阈值300、项数3、取数值项、48 参数）：
///         单特类 mod49：C = C(48,3)×48 = 830208，连错 p=48/49
///                       E = 830208 × (48/49)^300 ≈ 1707 条（实测 1720 条，吻合）
///         肖位类 mod12：连错 p=11/12
///                       E ≈ 190256 × (11/12)^300 ≈ 8.8e-7 条（实测 0 条，吻合「永远 0」）
///
///   级别 1（N 期内命中 M 期，W1Engine.Judge case 1）：
///      E = C × P(X ≥ hitM)，X ~ 二项分布 B(windowN, p)，p = 1/modN
///      P = Σ(k=hitM..windowN) C(windowN,k) p^k (1-p)^(windowN-k)
///      （n ≤ 1500，直接按 log 空间 log-sum-exp 求和，避免下溢成 0 后误判）
///
///   判定阈值：
///      E < 0.01 → 强提示（几乎不可能，先弹确认框）
///      E < 1    → 弱提示（很低，要跑很久；同样先弹确认框）
///      其它     → null（不打扰）
///
/// 注意：这里只是概率估算，不是引擎判定；界面拿到提示后由用户决定继续/取消，
/// 任何计算路径都不读这个类的返回值。
/// </summary>
public static class XyPlanSanity
{
	/// <summary>强提示阈值：期望命中条数低于这个值，基本可以断定跑完是空结果。</summary>
	public const double StrongBelow = 0.01;
	/// <summary>弱提示阈值：低于这个值要跑很久才可能出一条。</summary>
	public const double WeakBelow = 1.0;

	/// <summary>
	/// 估算并返回提示；返回 null = 不提示。
	/// 不带方向的重载按「连错」这一支（p = 1 - 1/modN）估算：它比连准宽松，
	/// 连它都算不出公式时一定该提示；界面请用带 lianCuo 的重载传实际阶段。
	/// </summary>
	public static string Warn(string attrClass, int terms, int level, int windowN, int hitM, long paramCount, int modN)
	{
		double log10E;
		return Warn(attrClass, terms, level, windowN, hitM, paramCount, modN, true, out log10E);
	}

	/// <summary>
	/// 同上，带实际方向与期望值输出（log10E 供「空结果补一句」复用）。
	/// lianCuo = true 表示阶段「连错」（p = 1-1/modN），false 表示「连准」（p = 1/modN）。
	/// log10E 用 10 为底：E = 10^log10E，这样 300 期连对（约 1e-324）也不会下溢成 0。
	/// </summary>
	public static string Warn(string attrClass, int terms, int level, int windowN, int hitM,
		long paramCount, int modN, bool lianCuo, out double log10E)
	{
		log10E = double.NaN;
		if (string.IsNullOrEmpty(attrClass)) attrClass = "该属性类";
		if (terms <= 0 || windowN <= 0 || paramCount <= 0 || modN <= 1) return null;
		if (level != 0 && level != 1) return null;      // 其它级别不做估算（条件组合太多，硬估会误导）
		if (terms > paramCount) return null;            // 组合数为 0

		double cand = CandidateCount(paramCount, terms, modN);
		if (cand < 1.0) return null;
		int valueCount = Math.Max(1, modN - 1);

		double p;
		double log10P;                    // 一条候选通过本次级别判定的概率（log10）
		string why;
		if (level == 0)
		{
			p = lianCuo ? 1.0 - 1.0 / modN : 1.0 / modN;
			log10P = windowN * Math.Log10(p);
			why = "原因：" + attrClass + " 单期" + (lianCuo ? "不命中" : "命中") + "率约 "
				+ RatioText(p, modN, lianCuo) + "，" + windowN + " 期连续" + (lianCuo ? "不命中" : "命中")
				+ "的概率约 " + FormatE(log10P) + "。";
		}
		else
		{
			p = 1.0 / modN;
			log10P = Log10BinomialTail(windowN, p, Math.Max(1, hitM));
			why = "原因：" + attrClass + " 单期命中率约 1/" + modN + "，"
				+ windowN + " 期内命中至少 " + Math.Max(1, hitM) + " 期的概率约 "
				+ FormatE(log10P) + "。";
		}
		log10E = Math.Log10(cand) + log10P;

		// 建议值：把「连续期数」降到多少，期望才回到 1 条以上；
		// 把「N期内命中M期」的 M 取成随机水平（N × 1/modN），否则等于没筛。
		int suggestM = SuggestHitM(windowN, modN);
		string span = level == 0 ? "连续 " + windowN + " 期"
			: windowN + " 期内命中 " + Math.Max(1, hitM) + " 期";
		string suggestion;
		if (level == 0)
		{
			int suggestN = SuggestWindow(Math.Log10(cand), Math.Log10(p));
			string suggestNText = suggestN >= 1
				? "把连续期数降到 " + suggestN + " 期"
				: "连续期数降到 1 期也几乎不可能（试试减少参数/项数）";
			suggestion = "建议把级别改成「" + windowN + "期内命中 " + suggestM + " 期」，或" + suggestNText + "。";
		}
		else
		{
			int needM = SuggestHitMForExpectation(windowN, p, Math.Log10(cand));
			suggestion = "建议把「" + windowN + "期内命中」的 M 提到 " + needM
				+ " 期以上，或减少参数/项数（当前 M=" + Math.Max(1, hitM) + "）。";
		}

		if (log10E < Math.Log10(StrongBelow))
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("这个设置几乎不可能有公式命中：").Append(attrClass).Append(" + ").Append(span)
				.Append("，按概率估算期望约 ").Append(FormatE(log10E)).Append(" 条。");
			sb.Append('\n').Append(why)
				.Append("候选公式约 ").Append(cand.ToString("N0")).Append(" 条（C(")
				.Append(paramCount).Append(',').Append(terms).Append(") × ").Append(valueCount).Append("）。");
			sb.Append('\n').Append(suggestion);
			return sb.ToString();
		}
		if (log10E < Math.Log10(WeakBelow))
		{
			return "命中率很低（期望约 " + FormatE(log10E) + " 条），可能要跑很久。\n"
				+ why + "\n" + suggestion;
		}
		return null;
	}

	/// <summary>
	/// 方案（窗口7）开跑前的检查：扫 .fan 里「窗口1 · 设置窗口控件值」步骤的设置表，
	/// 按它的级别/阈值/项数估一次；没有这种步骤、或估出来不缺公式就返回 null。
	/// </summary>
	internal static string WarnPlan(XyFanScheme sc, out double log10E)
	{
		log10E = double.NaN;
		if (sc == null || sc.Flat == null) return null;
		for (int i = 0; i < sc.Flat.Count; i++)
		{
			XyFanStep st = sc.Flat[i];
			if (st == null || st.Window != 1 || st.WorkType != 1) continue;   // 1/1 = 设置窗口控件值
			long[] f = PlanStepCheck.SetValuesOf(sc, st);
			if (f == null || f.Length < 55) continue;
			int level = (int)f[2];
			if (level != 0 && level != 1) continue;
			int windowN = (int)f[41];
			int terms = (int)f[6] + 1;
			int cls = (int)f[3];
			int mod = (cls >= 0 && cls < MxyEngine.ClassMods.Length) ? MxyEngine.ClassMods[cls] : 49;
			bool lianCuo = f[21] != 0;               // [21] = 一级连错
			int hitM = level == 1 ? Math.Max(1, (int)f[42]) : 1;
			int pc = PlanStepCheck.CountPickedParams(sc, st);
			if (pc <= 0) pc = ParamPool.Count;
			string name = (cls >= 0 && cls < MxyEngine.ClassNames.Length)
				? MxyEngine.ClassNames[cls] : ("自定属性#" + cls);
			double le;
			string msg = Warn(name, terms, level, windowN, hitM, pc, mod, lianCuo, out le);
			if (msg == null) continue;
			log10E = le;
			return "方案第 " + (i + 1) + " 步「设置窗口控件值」：\n" + msg;
		}
		return null;
	}

	/// <summary>E 的显示：10^log10E 的简短写法（很小时用 1e-507 这种，不显示成 0）。</summary>
	public static string FormatE(double log10E)
	{
		if (double.IsNaN(log10E)) return "未知";
		if (double.IsNegativeInfinity(log10E)) return "0";
		if (log10E >= 0.0) return "≥1";
		if (log10E >= -2.0) return Math.Pow(10.0, log10E).ToString("0.###");
		int exp = (int)Math.Floor(log10E);
		double mant = Math.Pow(10.0, log10E - exp);
		return mant.ToString("0.#") + "e" + exp;
	}

	/// <summary>建议命中期数：按随机水平 N/modN（低于它就没筛的意义）。</summary>
	public static int SuggestHitM(int windowN, int modN)
	{
		if (windowN <= 0 || modN <= 1) return 1;
		int m = (int)Math.Round(windowN / (double)modN);
		if (m < 1) m = 1;
		if (m > windowN) m = windowN;
		return m;
	}

	// ---------------------------------------------------------------- 内部算法

	/// <summary>候选公式数 = C(参数数, 项数) × (模数-1)；用 double 防 long 溢出。</summary>
	private static double CandidateCount(long paramCount, int terms, int modN)
	{
		if (terms <= 0 || terms > paramCount) return 0;
		long n = paramCount;
		int k = terms;
		if (k > n - k) k = (int)(n - k);      // C(n,k)=C(n,n-k)，减少循环
		double c = 1.0;
		for (int i = 1; i <= k; i++)
		{
			c = c * (n - k + i) / i;
			if (double.IsInfinity(c)) return double.MaxValue;
		}
		return c * Math.Max(1, modN - 1);
	}

	/// <summary>二项分布尾概率 P(X≥m)（X~B(n,p)）的 log10；log-sum-exp 防下溢。</summary>
	private static double Log10BinomialTail(int n, double p, int m)
	{
		if (m <= 0) return 0.0;
		if (m > n) return double.NegativeInfinity;
		if (p <= 0.0) return double.NegativeInfinity;
		if (p >= 1.0) return 0.0;
		double lp = Math.Log(p);
		double lq = Math.Log(1.0 - p);
		double logC = 0.0;
		for (int i = 1; i <= m; i++) logC += Math.Log((n - m + i) / (double)i);
		double max = double.NegativeInfinity;
		double sum = 0.0;
		for (int k = m; k <= n; k++)
		{
			if (k > m) logC += Math.Log((n - k + 1) / (double)k);
			double t = logC + k * lp + (n - k) * lq;
			if (t > max)
			{
				sum = sum * Math.Exp(max - t) + 1.0;
				max = t;
			}
			else
			{
				sum += Math.Exp(t - max);
			}
		}
		if (double.IsNegativeInfinity(max)) return double.NegativeInfinity;
		return (max + Math.Log(sum)) / Math.Log(10.0);
	}

	/// <summary>
	/// 级别 1 的建议命中数：在 1..windowN 里找到**仍然能留下至少 1 条**的最大 M
	/// （比它再高就几乎筛空；取随机水平以下也没意义）。
	/// </summary>
	private static int SuggestHitMForExpectation(int windowN, double p, double log10Cand)
	{
		if (windowN <= 0) return 1;
		double target = -log10Cand;                             // log10 P ≥ target 等价于 E ≥ 1
		int lo = 1, hi = windowN, best = 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) / 2;
			if (Log10BinomialTail(windowN, p, mid) >= target) { best = mid; lo = mid + 1; }
			else hi = mid - 1;
		}
		return best;
	}

	/// <summary>把连续期数降到多少，期望才回到 1 条以上（0 = 连 1 期都不可能）。</summary>
	private static int SuggestWindow(double log10Cand, double log10P)
	{
		if (double.IsNaN(log10P) || double.IsNaN(log10Cand)) return 0;
		if (log10P >= 0.0) return 1500;
		double n = -log10Cand / log10P;            // E = 1 → log10E = 0
		if (n < 1.0) return 0;
		if (n > 1500.0) return 1500;               // 界面期数上限 1500
		return (int)Math.Floor(n);
	}

	/// <summary>「1/12（8.3%）」「1-1/49（98.0%）」这种给用户看的通过率写法。</summary>
	private static string RatioText(double p, int modN, bool lianCuo)
	{
		string head = lianCuo ? ("1-1/" + modN) : ("1/" + modN);
		return head + "（" + (p * 100.0).ToString("0.#") + "%）";
	}
}
