using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace QFApp.Services;

// ============================================================================
// 窗口2「公式验证」剩下的 5 个功能 —— 逐行照 Dth742\BaseData.cpp 翻译
//
//   批量验证       MakeXy2PlYangzheng      26364  → 逐条 GetXy2GongshiPyz     35009
//   球模批量验证   MakeXy2PlYangzhengM49   26456  → 逐条 GetXy2GongshiPyzMs   35474
//   定位批量验证   MakeXy2PlYangzhengDawei 26544  → 逐条 GetXy2GongshiPyzQy    35259
//                                                    命中比对 HeduiResult      34983
//                                                             HeduiResultQy    35231
//   公式挑选       MakeXy2GongshiZuheTiaoxuan 54447 + GetGongshiZuheTiaojian  54226
//                                                 + GetXy2GongshiZuheData      54655
//                                                 + TiaoxuanGongshiInZuheTiaojian 54776
//                                                 + GetGongshiZuheText         54374
//   公式变异       MakeXy2GongshiBianyi    34748
//
// 说明（与既有 XyVerify.cs 的分工）：
//   XyVerify.Run 是窗口2「验证 / 球模验证 / 定位验证」的输出格式（GetXyGongshiYangzhengData 26008）。
//   本文件是「批量」三个功能自己的输出格式（GetXy2GongshiPyz 35009 系列，收尾是
//   「验证的公式 / 最久连命中 / 最久连不中 / 本次验证中」，没有「总期:」那一行），
//   两套格式在原版就是两个函数，所以这里按源码各自实现，不互相调用。
//   数值内核（号码→属性值）复用已核对的 MxyEngine.Attributes / XyClassValue.Of。
// ============================================================================

/// <summary>
/// 一条公式的批量验证结果。字段与源码 GetXy2GongshiPyz 的局部变量一一对应：
/// nTotalZhong / nMaxLianZhong / nMaxLianNoZhong / nPosMaxLianzhong / nPosMaxLiancuo /
/// nStateLast / nLianxu。
/// </summary>
internal sealed class XyW2Stats
{
	/// <summary>公式类有效、期次足够，确实算过。</summary>
	public bool Valid;

	/// <summary>逐期明细 + 收尾统计（原版写进临时文件的全部文本）。</summary>
	public string Text = "";

	/// <summary>没有输出时的原因（期次不足 / 公式类无效）。</summary>
	public string Note = "";

	public int TotalTerms;        // nTotalTerms
	public int TotalZhong;        // nTotalZhong
	public int MaxLianZhong;      // nMaxLianZhong
	public int MaxLianNoZhong;    // nMaxLianNoZhong
	public int PosMaxLianZhong;   // nPosMaxLianzhong（原版存 nRow-1，-1 表示没有）
	public int PosMaxLianCuo;     // nPosMaxLiancuo
	public int CurLian;           // nLianxu（末段长度）
	public bool CurIsZhong;       // nStateLast == 1

	/// <summary>逐期对错（只含参与统计的期：i &lt; endIndex），公式挑选复用这份。</summary>
	public List<bool> Hits = new List<bool>();
}

/// <summary>
/// GetXy2GongshiPyz(35009) / GetXy2GongshiPyzMs(35474) / GetXy2GongshiPyzQy(35259)
/// 三个函数的逐行翻译。差异只在「当期结果值怎么算」和「怎么比对下期」，统计段三份源码完全一样。
/// </summary>
internal static class XyW2Engine
{
	/// <summary>anFangxiangName：0..5 平码一~六，6 特别号，7 平码，8 平特。</summary>
	public static readonly string[] DirNames =
	{
		"平码一", "平码二", "平码三", "平码四", "平码五", "平码六",
		"特别号", "平码", "平特"
	};

	/// <summary>期数上限（源码 nTotalTerms 用 long，实际界面 1..99）。</summary>
	public const int MaxTerms = 99;

	public static int NormDir(int dir)
	{
		return (dir >= 0 && dir <= 8) ? dir : 6;
	}

	public static string DirName(int dir)
	{
		return DirNames[NormDir(dir)];
	}

	/// <summary>FenjieJishuanFangxiang：把 0..8 拆成具体方向。7=全部平码，8=平码+特码。</summary>
	public static List<int> SplitDir(int dir)
	{
		List<int> list = new List<int>();
		int d = NormDir(dir);
		if (d < 7) list.Add(d);
		else if (d == 7) for (int i = 0; i <= 5; i++) list.Add(i);
		else for (int i = 0; i <= 6; i++) list.Add(i);
		return list;
	}

	/// <summary>GetFmNianQiText / GetWagerText(n,0,-1)：2026年第323期。</summary>
	public static string PeriodText(XyVerify.Row r)
	{
		if (r == null) return "";
		return r.Year + "年第" + r.Period.ToString("000") + "期";
	}

	/// <summary>GetWagerText(nRow,0,sort)：2026年第323期:33-08-02-09-15-41-T47（大小序排前六个）。</summary>
	public static string WagerText(XyVerify.Row r, bool sizeOrder)
	{
		if (r == null) return "";
		int[] b = new int[6];
		Array.Copy(r.Balls, b, 6);
		if (sizeOrder) Array.Sort(b);
		StringBuilder sb = new StringBuilder();
		sb.Append(PeriodText(r)).Append(':');
		for (int i = 0; i < 6; i++) sb.Append(b[i].ToString("00")).Append('-');
		sb.Append('T').Append(r.Balls[6].ToString("00"));
		return sb.ToString();
	}

	/// <summary>
	/// GetXy2GongshiText：公式头 + 各项 + 附加数值。
	/// 例：[D肖位类]平五波+平三波+平五肖+00（常数按 %02d 带正负号）。
	/// </summary>
	public static string FormulaText(FormulaParser.Formula f, int[] items, int number)
	{
		StringBuilder sb = new StringBuilder();
		sb.Append('[').Append(f != null && f.SizeOrder ? "D" : "L")
		  .Append(f == null || string.IsNullOrEmpty(f.Tag) ? "单特类" : f.Tag).Append(']');
		if (items != null)
		{
			bool first = true;
			for (int i = 0; i < items.Length; i++)
			{
				int item = items[i];
				int idx = item < 0 ? -item : item;
				if (idx < 0 || idx >= MxyEngine.Names.Length) continue;
				if (!first && item >= 0) sb.Append('+');
				sb.Append(item < 0 ? "-" : "");
				sb.Append(MxyEngine.Names[idx]);
				first = false;
			}
		}
		sb.Append(number >= 0 ? "+" + number.ToString("00") : "-" + (-number).ToString("00"));
		return sb.ToString();
	}

	/// <summary>源码里 strPlus.Format 的位数规则：项 9 用 %04d，7/8/79/80 用 %03d，其余 %02d。</summary>
	private static string ItemText(int item, int value)
	{
		if (item == 9) return value.ToString("0000");
		if (item == 7 || item == 8 || item == 79 || item == 80) return value.ToString("000");
		return value.ToString("00");
	}

	/// <summary>
	/// m_NameSxValueDA1Xy[pos + value - 1].m_cName：结果值的显示名。
	/// 口径与已验证的 XyVerify.ValueText 保持一致（同一张值名表）。
	/// </summary>
	public static string ValueText(int cls, int val, int year)
	{
		if (cls == 3 || cls == 22) return XyClassValue.AnimalName(val);
		if (cls == 9) return MxyEngine.WuXingNames[(val - 1) % 5];
		if (cls == 10) return new[] { "蓝波", "绿波", "红波" }[Math.Min(val - 1, 2)];
		return val.ToString("00");
	}

	/// <summary>
	/// 一条公式的批量验证。rows 按期次升序，endIndex 是基准期下标（原版 nPosScroll），
	/// totalTerms 是验证期数（原版 nTotalTerms），fangxiang 是 0..8，left/right 只给 Qy 用。
	/// detail=false 时只算不写逐期行（对应原版 m_anXy2Second[2]「无详细信息」）。
	/// </summary>
	public static XyW2Stats Run(FormulaParser.Formula f, List<XyVerify.Row> rows, int endIndex,
		int totalTerms, int fangxiang, XyVerify.Mode mode, int left, int right, bool detail)
	{
		XyW2Stats st = new XyW2Stats();
		st.TotalTerms = totalTerms;
		st.PosMaxLianZhong = -1;
		st.PosMaxLianCuo = -1;
		if (f == null || rows == null || rows.Count == 0) { st.Note = "没有开奖数据"; return st; }
		if (totalTerms < 1) { st.Note = "验证期数为 0"; return st; }

		int cls = XyClassValue.IndexOf(f.Tag);
		if (cls < 0)
		{
			// 源码：gongshit.m_nType 不在 0..g_nTypeCountXiazhu 内直接返回，什么都不写
			st.Note = "公式类无效：" + (string.IsNullOrEmpty(f.Tag) ? "（空）" : f.Tag);
			return st;
		}

		// 源码：if(gongshit.m_nType <0 || >=count || nPosScroll < nTotalTerms) return;
		if (endIndex < totalTerms) { st.Note = "期次不足：验证 " + totalTerms + " 期，但基准期只有第 " + (endIndex + 1) + " 期"; return st; }

		int mog = XyClassTables.Mods[cls];
		int[] items = f.Terms == null ? new int[0] : f.Terms;
		int number = f.Const;
		bool sizeOrder = f.SizeOrder;

		// Pyz 用公式自己的模数；Qy 还要按模数收缩左右界；Ms 固定 49 球模
		int zuo = Math.Max(0, left);
		int you = Math.Max(0, right);
		if (mode == XyVerify.Mode.Dingwei)
		{
			while (zuo + you + 1 >= mog)
			{
				if (you > 0) you--;
				else zuo--;
				if (zuo < 0 && you <= 0) break;
			}
			if (zuo < 0) zuo = 0;
		}

		List<int> dirs = SplitDir(fangxiang);
		StringBuilder body = new StringBuilder();

		int stateLast = -1;                  // nStateLast
		int posMaxZhong = -1, posMaxCuo = -1; // nPosMaxLianzhong / nPosMaxLiancuo
		int maxZhong = 0, maxCuo = 0;         // nMaxLianZhong / nMaxLianNoZhong
		int lianxu = 0;                       // nLianxu
		int totalZhong = 0;                   // nTotalZhong

		int start = endIndex - totalTerms;
		if (start < 0) start = 0;

		for (int i = start; i <= endIndex && i < rows.Count; i++)
		{
			XyVerify.Row r = rows[i];
			bool tongjiValid = i < endIndex;      // nTongjiValid

			// m_SiXyCanshuDA1[nRow].m_SiXyCanshu[sort].m_XyCanshu[item]
			int[] attrs = MxyEngine.Attributes(r.Balls, sizeOrder, r.Period, 0, r.Year, 1, 1);

			int result = 0;
			StringBuilder col = new StringBuilder("[");
			bool firstItem = true;
			for (int t = 0; t < items.Length; t++)
			{
				int item = items[t];
				if (item < 0 || item >= MxyEngine.Names.Length) continue;   // 源码 nItem 越界就跳过
				int value = attrs[item];
				result += value;
				if (!firstItem) col.Append('+');
				col.Append(ItemText(item, value));
				firstItem = false;
			}

			// 附加数值
			result += number;
			col.Append(number >= 0 ? " +" + Math.Abs(number).ToString("00") : " -" + Math.Abs(number).ToString("00")).Append(']');

			// 当期结果值
			if (mode == XyVerify.Mode.Qiumo)
			{
				// GetXy2GongshiPyzMs：先 % 49 得号码，再查该号码在该类下的属性值，
				// 年偏移用 nRow+1 期的（源码 m_long4DA1SxPos[nRow+1]）。
				result %= 49;
				if (result <= 0) result += 49;
				int yearNext = (i + 1 < rows.Count) ? rows[i + 1].Year : r.Year;
				int mapped = XyClassValue.Of(cls, result, yearNext);
				if (mapped > 0) result = mapped;
			}
			else
			{
				// Pyz / Qy：nResult %= m_nTotal; if(<=0) += m_nTotal;
				result %= mog;
				if (result <= 0) result += mog;
			}

			// 显示 + 比对
			bool[] region = null;
			if (mode == XyVerify.Mode.Dingwei)
			{
				region = new bool[mog + 1];
				StringBuilder names = new StringBuilder();
				for (int k = result - zuo; k <= result + you; k++)
				{
					int v = k;
					if (v < 1) v += mog;          // 源码只做一次越界修正（左右界已被收缩到 < 模数）
					else if (v > mog) v -= mog;
					if (v >= 1 && v <= mog)
					{
						region[v] = true;
						names.Append(ValueText(cls, v, r.Year)).Append(',');
					}
				}
				body.Append(WagerText(r, sizeOrder)).Append(' ').Append(names).Append(' ');
			}
			else
			{
				body.Append(WagerText(r, sizeOrder)).Append(' ')
					.Append(ValueText(cls, result, r.Year)).Append(", ");
			}

			// HeduiResult / HeduiResultQy：下期各方向号码在本类下的属性值是否命中
			int right1 = 0;
			if (i + 1 < rows.Count)
			{
				XyVerify.Row nxt = rows[i + 1];
				right1 = 0;
				foreach (int d in dirs)
				{
					int ball = nxt.Balls[d];
					if (ball < 1 || ball > 49) continue;
					int actual = XyClassValue.Of(cls, ball, nxt.Year);
					if (region != null)
					{
						if (actual >= 1 && actual <= mog && region[actual]) { right1 = 1; break; }
					}
					else if (actual == result) { right1 = 1; break; }
				}
			}
			else
			{
				right1 = -1;          // 没有下期：不统计
			}

			body.Append(right1 == 1 ? "√ " : "   ").Append(col).Append('\n');

			// 统计段（三份源码一致）
			if (tongjiValid && right1 >= 0)
			{
				if (right1 == 1) totalZhong++;
				if (stateLast < 0)
				{
					lianxu = 1;
					stateLast = right1;
				}
				else
				{
					if (stateLast == right1) lianxu++;
					else
					{
						if (right1 == 1)          // 以前连不中，现在命中
						{
							if (lianxu >= maxCuo)
							{
								maxCuo = lianxu;
								posMaxCuo = i - 1;
							}
						}
						else                       // 以前连中，现在没中
						{
							if (lianxu >= maxZhong)
							{
								maxZhong = lianxu;
								posMaxZhong = i - 1;
							}
						}
						stateLast = right1;
						lianxu = 1;
					}
				}
			}
			else if (i == endIndex)
			{
				// 末期的收尾结算
				if (maxCuo < lianxu && stateLast == 0)
				{
					posMaxCuo = i - 1;
					maxCuo = lianxu;
				}
				if (maxZhong < lianxu && stateLast == 1)
				{
					posMaxZhong = i - 1;
					maxZhong = lianxu;
				}
			}

			if (tongjiValid) st.Hits.Add(right1 == 1);
		}

		st.Valid = true;
		st.TotalZhong = totalZhong;
		st.MaxLianZhong = maxZhong;
		st.MaxLianNoZhong = maxCuo;
		st.PosMaxLianZhong = posMaxZhong;
		st.PosMaxLianCuo = posMaxCuo;
		st.CurLian = lianxu;
		st.CurIsZhong = stateLast == 1;

		// 收尾显示
		StringBuilder sb = new StringBuilder();
		if (detail) sb.Append(body);
		if (mode == XyVerify.Mode.Dingwei)
			sb.Append("验证的公式:").Append(FormulaText(f, items, number))
			  .Append(" (左界").Append(zuo).Append(",右界").Append(you).Append(")\n");
		else
			sb.Append("验证的公式:").Append(FormulaText(f, items, number)).Append(" \n");
		if (maxZhong > 0)
			sb.Append("最久连命中: ").Append(maxZhong.ToString("00")).Append("期, 落在")
			  .Append(PosPeriodText(rows, posMaxZhong)).Append(" 附近.\n");
		if (maxCuo > 0)
			sb.Append("最久连不中: ").Append(maxCuo.ToString("00")).Append("期, 落在")
			  .Append(PosPeriodText(rows, posMaxCuo)).Append(" 附近.\n");
		if (totalTerms > 0)
			sb.Append("本次验证中: ").Append(totalTerms.ToString("00")).Append("期内命中 ")
			  .Append(totalZhong.ToString("00")).Append("期, 命中率为: ")
			  .Append(totalZhong * 100 / totalTerms).Append("%.\n");
		sb.Append('\n');
		st.Text = sb.ToString();
		return st;
	}

	private static string PosPeriodText(List<XyVerify.Row> rows, int pos)
	{
		if (rows == null || pos < 0 || pos >= rows.Count) return "（无）";
		return PeriodText(rows[pos]);
	}
}

/// <summary>
/// MakeXy2PlYangzheng(26364) / MakeXy2PlYangzhengM49(26456) / MakeXy2PlYangzhengDawei(26544)
/// 的公共流程：写验证条件 → 逐行读公式 → 调单条验证 → 收尾写处理条数。
/// </summary>
internal static class XyW2Batch
{
	/// <summary>逐条明细最多显示多少条；超出只出「总期/命中/命中率/最久连中/最久连不中/当前」汇总行。</summary>
	public const int DetailLimit = 20;

	public static string Run(XyFuncContext ctx, XyVerify.Mode mode)
	{
		if (ctx == null) return "批量验证：上下文为空。";
		StringBuilder sb = new StringBuilder();

		int totalTerms = ctx.Terms;
		if (totalTerms < 1) totalTerms = 10;
		if (totalTerms > XyW2Engine.MaxTerms) totalTerms = XyW2Engine.MaxTerms;
		int dir = XyW2Engine.NormDir(ctx.Dir);
		int left = Math.Max(0, ctx.Left);
		int right = Math.Max(0, ctx.Right);
		int bad;
		List<FormulaParser.Formula> list = ParseFormulas(ctx, out bad);

		List<XyVerify.Row> rows = ctx.Rows;
		int end = rows == null || rows.Count == 0 ? 0 : Math.Min(Math.Max(0, ctx.EndIndex), rows.Count - 1);
		XyVerify.Row baseRow = (rows != null && rows.Count > 0) ? rows[end] : null;

		// 验证条件（源码三处 Format 的文本）
		//   逍遥  ：验证的条件:%s位置,验证%d期,%s方向.
		//   球模  ：球模验证的条件:%s位置,验证%d期,%s方向.
		//   定位  ：验证的条件:%s位置,验证%d期,%s方向,左界%d,右界%d.
		sb.Append(mode == XyVerify.Mode.Qiumo ? "球模验证的条件:" : "验证的条件:")
		  .Append(XyW2Engine.PeriodText(baseRow)).Append("位置,验证")
		  .Append(totalTerms).Append("期,").Append(XyW2Engine.DirName(dir)).Append("方向");
		if (mode == XyVerify.Mode.Dingwei)
			sb.Append(",左界").Append(left).Append(",右界").Append(right);
		sb.Append(".\n");
		sb.Append('\n');

		if (rows == null || rows.Count == 0)
		{
			sb.Append("没有开奖数据，无法批量验证。\n");
			return sb.ToString();
		}
		if (list.Count == 0)
		{
			sb.Append("输入框里没有可解析的公式").Append(bad > 0 ? "（跳过 " + bad + " 行）" : "").Append("。\n");
			sb.Append("可粘贴的公式行：[D肖位类]平五波+平三波+平五肖+00  或  平五波+平三波+1\n");
			return sb.ToString();
		}

		bool detail = list.Count <= DetailLimit;
		int done = 0, skipped = 0;
		int sumTerms = 0, sumHits = 0, maxZhong = 0, maxCuo = 0, curZhong = 0;
		StringBuilder compact = new StringBuilder();

		foreach (FormulaParser.Formula f in list)
		{
			XyW2Stats st = XyW2Engine.Run(f, rows, end, totalTerms, dir, mode, left, right, detail);
			if (!st.Valid)
			{
				skipped++;
				if (detail) sb.Append(XyW2Engine.FormulaText(f, f.Terms, f.Const)).Append("  →  ").Append(st.Note).Append('\n');
				continue;
			}
			done++;
			sb.Append(st.Text);
			sumTerms += totalTerms;
			sumHits += st.TotalZhong;
			if (st.MaxLianZhong > maxZhong) maxZhong = st.MaxLianZhong;
			if (st.MaxLianNoZhong > maxCuo) maxCuo = st.MaxLianNoZhong;
			if (st.CurIsZhong) curZhong++;
			if (!detail)
			{
				compact.Append(XyW2Engine.FormulaText(f, f.Terms, f.Const)).Append("  总期:")
					.Append(totalTerms).Append(" 命中:").Append(st.TotalZhong)
					.Append(" 命中率:").Append(totalTerms > 0 ? st.TotalZhong * 100 / totalTerms : 0)
					.Append("% 最久连中:").Append(st.MaxLianZhong)
					.Append(" 最久连不中:").Append(st.MaxLianNoZhong)
					.Append(" 当前:").Append(st.CurLian == 0 ? "—" : (st.CurIsZhong ? "连中" : "连不中") + st.CurLian)
					.Append('\n');
			}
		}

		if (!detail)
		{
			sb.Append("—— 公式 ").Append(list.Count).Append(" 条，超过 ").Append(DetailLimit)
			  .Append(" 条，只出汇总行 ——\n");
			sb.Append(compact);
			sb.Append('\n');
			sb.Append("—— 汇总 ——\n");
			sb.Append("总期:").Append(totalTerms).Append(" 命中:").Append(sumHits)
			  .Append(" 命中率:").Append(sumTerms > 0 ? sumHits * 100 / sumTerms : 0).Append("%")
			  .Append(" 最久连中:").Append(maxZhong)
			  .Append(" 最久连不中:").Append(maxCuo)
			  .Append(" 当前:连中 ").Append(curZhong).Append('/').Append(done).Append(" 条\n");
			sb.Append('\n');
		}

		// 源码收尾：公式验证:处理了%d条公式
		sb.Append("公式验证:处理了").Append(done).Append("条公式");
		if (skipped > 0) sb.Append("（跳过 ").Append(skipped).Append("条：期次不足或公式类无效）");
		sb.Append('\n');
		return sb.ToString();
	}

	/// <summary>解析 ctx.Input；没有类前缀的行套用界面选的公式类（与原版 ChangeXyTextToGongshi 一致）。</summary>
	/// <summary>TextParam 可能是目录、也可能是 txt 文件；是文件就读它，是目录就用目录里第一个 txt。</summary>
	internal static string FormulaFileOf(string textParam)
	{
		try
		{
			if (string.IsNullOrEmpty(textParam)) return "";
			string p = textParam.Trim().Trim('"');
			if (p.Length == 0) return "";
			if (System.IO.File.Exists(p)) return p;
			if (System.IO.Directory.Exists(p))
			{
				string[] fs = System.IO.Directory.GetFiles(p, "*.txt");
				System.Array.Sort(fs, System.StringComparer.OrdinalIgnoreCase);
				if (fs.Length > 0) return fs[0];
			}
		}
		catch
		{
		}
		return "";
	}

	public static List<FormulaParser.Formula> ParseFormulas(XyFuncContext ctx, out int bad)
	{
		bad = 0;
		List<FormulaParser.Formula> list = FormulaParser.Parse(ctx.Input == null ? "" : ctx.Input, out bad);
		// 公式挑选这类步骤，公式其实是放在「步骤参数里的 txt 文件」里（桌面版就是这么存的）。
		// 输入框为空、或者一行都解析不出来时，去读那个文件。
		if (list.Count == 0)
		{
			string fp = FormulaFileOf(ctx.TextParam);
			if (fp.Length > 0)
			{
				try
				{
					string text = System.IO.File.ReadAllText(fp);
					int b2;
					List<FormulaParser.Formula> fromFile = FormulaParser.Parse(text, out b2);
					if (fromFile.Count > 0) { list = fromFile; bad = b2; }
				}
				catch
				{
				}
			}
		}
		int cls = (ctx.ClassIdx >= 0 && ctx.ClassIdx < XyClassValue.Count) ? ctx.ClassIdx : 0;
		foreach (FormulaParser.Formula f in list)
		{
			if (f.Mod <= 0)
			{
				f.Mod = XyClassValue.ModOf(cls);
				f.Tag = XyClassValue.NameOf(cls);
			}
		}
		return list;
	}
}

/// <summary>
/// MakeXy2GongshiZuheTiaoxuan(54447) + GetXy2GongshiZuheData(54655)
/// + TiaoxuanGongshiInZuheTiaojian(54776) + GetGongshiZuheText(54374)：公式挑选。
/// 条件文本形如「总对&gt;=5 且 总对&lt;=6」，行与行之间是「或」。
/// </summary>
internal static class XyW2Pick
{
	/// <summary>ZUHE_GONGSHI_TIAOXUAN 的一个条件。</summary>
	private sealed class Cond
	{
		public int Type;    // 1总对 2总错 3历史最多连对 4历史最多连错 5最后连对 6最后连错 7准确率
		public int Compare; // 1= 2&gt; 3&lt; 4&lt;&gt; 5&gt;= 6&lt;=
		public int Data;
	}

	/// <summary>GONGSHI_ZUHE_DATA。</summary>
	private sealed class ZuheData
	{
		public int TotalRight;
		public int TotalError;
		public int MaxLianRight;
		public int MaxLianError;
		public int CurLianRight;
		public int CurLianError;
		public int PercentRight;
	}

	private static readonly string[] TypeNames =
	{
		"", "总对", "总错", "历史最多连对", "历史最多连错", "最后连对", "最后连错", "准确率"
	};

	public static string Run(XyFuncContext ctx)
	{
		if (ctx == null) return "公式挑选：上下文为空。";
		StringBuilder sb = new StringBuilder();

		string condText = (ctx.ParamAText == null ? "" : ctx.ParamAText).Trim();
		if (condText.Length == 0)
		{
			sb.Append("公式挑选：参数A 里要填条件文本。\n");
			sb.Append("例：总对>=5 且 总对<=6   或   最后连对>=3   或   历史最多连对>=4 且 准确率>=60\n");
			sb.Append("支持的条件名：总对 / 总错 / 历史最多连对 / 历史最多连错 / 最后连对 / 最后连错 / 准确率\n");
			sb.Append("支持的比较：=  >  <  <>  >=  <=（也可以写 ≥ ≤ ≠），同一行用「且」连接，多行/分号之间是「或」。\n");
			return sb.ToString();
		}

		string err;
		List<List<Cond>> conds = ParseConditions(condText, out err);
		if (conds == null)
		{
			sb.Append("公式挑选：条件「").Append(condText).Append("」解析失败 —— ").Append(err).Append('\n');
			return sb.ToString();
		}

		int bad;
		List<FormulaParser.Formula> list = XyW2Batch.ParseFormulas(ctx, out bad);
		List<XyVerify.Row> rows = ctx.Rows;
		if (rows == null || rows.Count == 0)
		{
			sb.Append("公式挑选：没有开奖数据。\n");
			return sb.ToString();
		}
		if (list.Count == 0)
		{
			sb.Append("公式挑选：输入框里没有可解析的公式").Append(bad > 0 ? "（跳过 " + bad + " 行）" : "").Append("。\n");
			return sb.ToString();
		}

		int totalTerms = ctx.Terms > 0 ? ctx.Terms : 10;
		if (totalTerms > XyW2Engine.MaxTerms) totalTerms = XyW2Engine.MaxTerms;
		int end = Math.Min(Math.Max(0, ctx.EndIndex), rows.Count - 1);
		int dir = XyW2Engine.NormDir(ctx.Dir);

		// 表头（源码：公式挑选条件:%s,查询%d期,%s）
		sb.Append("公式挑选条件:").Append(CondText(conds))
		  .Append(",查询").Append(totalTerms).Append("期,").Append(XyW2Engine.DirName(dir)).Append("方向");
		if (bad > 0) sb.Append(",跳过").Append(bad).Append("行");
		sb.Append('\n');

		int picked = 0;
		int shown = 0;
		const int ShowLimit = 300;
		StringBuilder matched = new StringBuilder();
		foreach (FormulaParser.Formula f in list)
		{
			XyW2Stats st = XyW2Engine.Run(f, rows, end, totalTerms, dir, XyVerify.Mode.Xiaoyao, 0, 0, false);
			if (!st.Valid) continue;
			ZuheData data = FromHits(st.Hits, totalTerms);
			if (!AllMatch(data, conds)) continue;
			picked++;
			if (shown < ShowLimit)
			{
				shown++;
				matched.Append(XyW2Engine.FormulaText(f, f.Terms, f.Const)).Append('\n')
					.Append("    总对:").Append(data.TotalRight)
					.Append(" 总错:").Append(data.TotalError)
					.Append(" 准确率:").Append(data.PercentRight).Append('%')
					.Append(" 历史最多连对:").Append(data.MaxLianRight)
					.Append(" 历史最多连错:").Append(data.MaxLianError)
					.Append(" 最后连对:").Append(data.CurLianRight)
					.Append(" 最后连错:").Append(data.CurLianError)
					.Append('\n');
			}
		}

		// 源码收尾：%s公式挑选结果(公式%d条,挑选了%d条)
		sb.Append(XyW2Engine.PeriodText(rows[end])).Append("公式挑选结果(公式").Append(list.Count)
		  .Append("条,挑选了").Append(picked).Append("条):\n");
		if (picked == 0) sb.Append("没有符合条件的公式。\n");
		else
		{
			sb.Append(matched);
			if (picked > shown) sb.Append("……还有 ").Append(picked - shown).Append(" 条未列出\n");
		}
		return sb.ToString();
	}

	/// <summary>GetXy2GongshiZuheData(54655)：逐期对错序列 → 统计。</summary>
	private static ZuheData FromHits(List<bool> hits, int totalTerms)
	{
		ZuheData d = new ZuheData();
		if (hits == null || hits.Count == 0) return d;
		int stateLast = -1;
		int lianxu = 0;
		foreach (bool h in hits)
		{
			int right = h ? 1 : 0;
			if (right == 1) d.TotalRight++;
			else d.TotalError++;

			if (stateLast < 0)
			{
				lianxu = 1;
				stateLast = right;
			}
			else
			{
				if (stateLast == right) lianxu++;
				else
				{
					if (right == 1)
					{
						if (lianxu > d.MaxLianError) d.MaxLianError = lianxu;
					}
					else
					{
						if (lianxu > d.MaxLianRight) d.MaxLianRight = lianxu;
					}
					stateLast = right;
					lianxu = 1;
				}
			}
		}
		// 末尾结算：源码在最后一行写 m_sCurLianRight / m_sCurLianError
		if (stateLast > 0) d.CurLianRight = lianxu;
		else d.CurLianError = lianxu;
		if (totalTerms > 0) d.PercentRight = d.TotalRight * 100 / totalTerms;
		return d;
	}

	/// <summary>TiaoxuanGongshiInZuheTiaojian(54776)：行内全「且」成立，行间「或」。</summary>
	private static bool AllMatch(ZuheData d, List<List<Cond>> conds)
	{
		foreach (List<Cond> line in conds)
		{
			bool all = true;
			foreach (Cond c in line)
			{
				int value = ValueOf(d, c.Type);
				if (value < 0 || !Compare(value, c.Compare, c.Data)) { all = false; break; }
			}
			if (all) return true;
		}
		return false;
	}

	private static int ValueOf(ZuheData d, int type)
	{
		switch (type)
		{
			case 1: return d.TotalRight;
			case 2: return d.TotalError;
			case 3: return d.MaxLianRight;
			case 4: return d.MaxLianError;
			case 5: return d.CurLianRight;
			case 6: return d.CurLianError;
			case 7: return d.PercentRight;
			default: return -1;
		}
	}

	private static bool Compare(int a, int mode, int b)
	{
		switch (mode)
		{
			case 1: return a == b;
			case 2: return a > b;
			case 3: return a < b;
			case 4: return a != b;
			case 5: return a >= b;
			case 6: return a <= b;
			default: return false;
		}
	}

	/// <summary>GetGongshiZuheText(54374)：把条件还原成「总对&gt;=5 且 总对&lt;=6 或 …」。</summary>
	private static string CondText(List<List<Cond>> conds)
	{
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < conds.Count; i++)
		{
			if (i > 0) sb.Append(" 或 ");
			for (int k = 0; k < conds[i].Count; k++)
			{
				if (k > 0) sb.Append(" 且 ");
				Cond c = conds[i][k];
				sb.Append(TypeNames[c.Type]).Append(OpText(c.Compare)).Append(c.Data);
			}
		}
		return sb.ToString();
	}

	private static string OpText(int mode)
	{
		switch (mode)
		{
			case 1: return "=";
			case 2: return ">";
			case 3: return "<";
			case 4: return "<>";
			case 5: return ">=";
			case 6: return "<=";
			default: return "?";
		}
	}

	private static readonly Regex CondRx = new Regex(
		@"^\s*(?<name>[^<>=≤≥≠]+?)\s*(?<op>>=|<=|<>|!=|==|=|>|<|≥|≤|≠)\s*(?<num>-?\d+)\s*$",
		RegexOptions.Compiled);

	private static readonly Regex CondRx2 = new Regex(
		@"^\s*(?<name>[^<>=≤≥≠]+?)\s+(?<num>-?\d+)\s*$",
		RegexOptions.Compiled);

	private static List<List<Cond>> ParseConditions(string text, out string err)
	{
		err = "";
		List<List<Cond>> result = new List<List<Cond>>();
		string[] lines = text.Replace("\r", "").Split(new[] { '\n', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string rawLine in lines)
		{
			string line = rawLine.Trim();
			if (line.Length == 0) continue;
			string[] orParts = Regex.Split(line, "或|\\bOR\\b", RegexOptions.IgnoreCase);
			foreach (string orPart in orParts)
			{
				string seg = orPart.Trim();
				if (seg.Length == 0) continue;
				string[] andParts = Regex.Split(seg, "且|\\bAND\\b|\\band\\b", RegexOptions.IgnoreCase);
				List<Cond> list = new List<Cond>();
				foreach (string andPart in andParts)
				{
					string atom = andPart.Trim().Trim('，', ',').Trim();
					if (atom.Length == 0) continue;
					System.Text.RegularExpressions.Match m = CondRx.Match(atom);
					string name;
					string op;
					string numText;
					if (m.Success)
					{
						name = m.Groups["name"].Value;
						op = m.Groups["op"].Value;
						numText = m.Groups["num"].Value;
					}
					else
					{
						System.Text.RegularExpressions.Match m2 = CondRx2.Match(atom);
						if (!m2.Success)
						{
							err = "认不出这一段「" + atom + "」";
							return null;
						}
						name = m2.Groups["name"].Value;
						op = "=";
						numText = m2.Groups["num"].Value;
					}
					int type = TypeOf(name);
					if (type == 0)
					{
						err = "不认识的条件名「" + name.Trim() + "」";
						return null;
					}
					int cmp = CompareOf(op);
					if (cmp == 0)
					{
						err = "不认识的比较符「" + op + "」";
						return null;
					}
					int data;
					if (!int.TryParse(numText, out data))
					{
						err = "数值「" + numText + "」不是整数";
						return null;
					}
					Cond c = new Cond();
					c.Type = type;
					c.Compare = cmp;
					c.Data = data;
					list.Add(c);
				}
				if (list.Count > 0) result.Add(list);
			}
		}
		if (result.Count == 0)
		{
			err = "没有有效的条件";
			return null;
		}
		return result;
	}

	private static int TypeOf(string name)
	{
		string s = (name == null ? "" : name).Trim();
		switch (s)
		{
			case "总对": case "总中": case "总命中": case "总对期数": case "总对数":
				return 1;
			case "总错": case "总不中": case "总错期数": case "总错数":
				return 2;
			case "历史最多连对": case "最久连中": case "最久连对": case "历史最多连中": case "最多连对":
				return 3;
			case "历史最多连错": case "最久连不中": case "最久连错": case "历史最多连不中": case "最多连错":
				return 4;
			case "最后连对": case "当前连对": case "最后连中": case "当前连中": case "最后连对数":
				return 5;
			case "最后连错": case "当前连错": case "最后连不中": case "当前连不中": case "最后连错数":
				return 6;
			case "准确率": case "命中率": case "正确率":
				return 7;
			default:
				return 0;
		}
	}

	private static int CompareOf(string op)
	{
		switch ((op == null ? "" : op).Trim())
		{
			case "=": case "==": return 1;
			case ">": return 2;
			case "<": return 3;
			case "<>": case "!=": case "≠": return 4;
			case ">=": case "≥": return 5;
			case "<=": case "≤": return 6;
			default: return 0;
		}
	}
}

/// <summary>
/// MakeXy2GongshiBianyi(34748)：公式变异。
/// 参数A = 变化的参数项个数（源码 m_nNiuniuCanshuA），
/// 参数B = 1 时同时变常数（源码 m_nNiuniuCanshuB → nYouNumberBianyi）。
///
/// 源码要点（逐条对应）：
///   nMaxGongshiWei = m_nCount;  nMinGongshiWei = nMax - ParamA;  nMax--;
///   if(nMin &lt; 1) nMin = 1;        ← 第 0 项永远不参与变异
///   起始值：m_nItem[nMin..nMax] = 0,1,2,…（从 nMin 开始递增）
///   上界  ：m_nItem[nMax..nMin] = 参数总数, 参数总数-1, …
///   常数  ：变时 0..模数-1 轮换，进位后参数项才进一
///   进位后再做一次「严格递增」修补：if(item[k] &lt;= item[k-1]) item[k] = item[k-1]+1
/// </summary>
internal static class XyW2Variant
{
	/// <summary>单个公式最多输出多少条（源码不设上限，这里防止界面被几十万行拖死）。</summary>
	public const int MaxLinesPerFormula = 20000;

	/// <summary>一次调用最多输出多少条。</summary>
	public const int MaxLinesTotal = 60000;

	public static string Run(XyFuncContext ctx)
	{
		if (ctx == null) return "公式变异：上下文为空。";
		StringBuilder sb = new StringBuilder();

		int paramA = ctx.ParamA;
		if (paramA < 1) paramA = 1;
		bool numberBianyi = ctx.ParamB != 0;

		int bad;
		List<FormulaParser.Formula> bases = XyW2Batch.ParseFormulas(ctx, out bad);
		int totalCanshu = MxyEngine.Count;

		sb.Append("公式变异:参数项数 A=").Append(paramA)
		  .Append(",常数变化 ").Append(numberBianyi ? "开" : "关")
		  .Append(",参数总数=").Append(totalCanshu);
		if (bad > 0) sb.Append(",跳过").Append(bad).Append("行");
		sb.Append('\n').Append('\n');

		if (bases.Count == 0)
		{
			sb.Append("输入框里没有可解析的公式，没有可变异的对象。\n");
			return sb.ToString();
		}

		int totalOut = 0;
		foreach (FormulaParser.Formula f in bases)
		{
			int[] items = f.Terms == null ? new int[0] : f.Terms;
			int count = items.Length;
			if (count <= 1)
			{
				sb.Append(XyW2Engine.FormulaText(f, items, f.Const))
				  .Append("：只有 ").Append(count).Append(" 项，没有可变异的位置（源码同）。\n");
				continue;
			}

			int nMin = count - paramA;
			if (nMin < 1) nMin = 1;
			int nMax = count - 1;
			if (nMax < nMin)
			{
				sb.Append(XyW2Engine.FormulaText(f, items, f.Const)).Append("：项数不足，无法变异。\n");
				continue;
			}

			int mod = f.Mod > 0 ? f.Mod : 49;
			int[] cur = new int[count];
			int[] high = new int[count];
			Array.Copy(items, cur, count);
			Array.Copy(items, high, count);
			for (int k = nMin; k <= nMax; k++)
			{
				cur[k] = k - nMin;                       // 起始 0,1,2,…
				high[k] = totalCanshu - (nMax - k);      // 上界（nMax 处 = 参数总数）
			}
			int number = numberBianyi ? 0 : f.Const;     // 源码：变常数时 m_nNumber = 0

			int emitted = 0;
			bool finish = false;
			while (!finish)
			{
				if (totalOut >= MaxLinesTotal || emitted >= MaxLinesPerFormula) break;
				bool okItems = true;
				for (int k = 0; k < count; k++)
				{
					if (cur[k] < 0 || cur[k] >= totalCanshu) { okItems = false; break; }
				}
				if (okItems)
				{
					sb.Append(XyW2Engine.FormulaText(f, cur, number)).Append('\n');
					emitted++;
					totalOut++;
				}

				// 增 1，并判断是否结束（源码 nTiaozhengCanshu / nJinwei）
				int jinwei;
				int tiaozheng = 0;
				if (numberBianyi)
				{
					number++;
					if (number >= mod) { number = 0; jinwei = 1; }
					else jinwei = 0;
				}
				else
				{
					jinwei = 1;
				}

				if (jinwei != 0)
				{
					for (int k = nMax; k >= nMin; k--)
					{
						cur[k]++;
						if (cur[k] < high[k]) { jinwei = 0; break; }
						cur[k] = 0;
						tiaozheng = 1;
					}
					if (jinwei != 0) finish = true;
					else if (tiaozheng != 0)
					{
						for (int k = nMin + 1; k <= nMax; k++)
						{
							if (cur[k] <= cur[k - 1]) cur[k] = cur[k - 1] + 1;
						}
					}
				}
			}

			// 源码：公式变异:找到了[%s]的%d个变异公式.
			sb.Append("公式变异:找到了[").Append(XyW2Engine.FormulaText(f, items, f.Const)).Append("]的")
			  .Append(emitted).Append("个变异公式.");
			if (emitted >= MaxLinesPerFormula) sb.Append("（单条上限 ").Append(MaxLinesPerFormula).Append(" 条，已截断）");
			sb.Append('\n').Append('\n');
		}
		sb.Append("公式变异合计输出 ").Append(totalOut).Append(" 条。\n");
		return sb.ToString();
	}
}

// ============================== 注册的 5 个功能 ==============================

/// <summary>批量验证（逍遥方式）—— MakeXy2PlYangzheng 26364。</summary>
public sealed class XyFuncBatchVerify : IXyFunc
{
	public string Name { get { return "批量验证"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyW2Batch.Run(ctx, XyVerify.Mode.Xiaoyao);
	}
}

/// <summary>球模批量验证 —— MakeXy2PlYangzhengM49 26456。</summary>
public sealed class XyFuncBatchVerifyQiumo : IXyFunc
{
	public string Name { get { return "球模批量验证"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyW2Batch.Run(ctx, XyVerify.Mode.Qiumo);
	}
}

/// <summary>定位批量验证（区域）—— MakeXy2PlYangzhengDawei 26544。</summary>
public sealed class XyFuncBatchVerifyDingwei : IXyFunc
{
	public string Name { get { return "定位批量验证"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyW2Batch.Run(ctx, XyVerify.Mode.Dingwei);
	}
}

/// <summary>公式挑选(1) —— MakeXy2GongshiZuheTiaoxuan 54447。</summary>
public sealed class XyFuncPickFormulas : IXyFunc
{
	public string Name { get { return "公式挑选"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyW2Pick.Run(ctx);
	}
}

/// <summary>公式变异(2) —— MakeXy2GongshiBianyi 34748。</summary>
public sealed class XyFuncVariantFormulas : IXyFunc
{
	public string Name { get { return "公式变异"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyW2Variant.Run(ctx);
	}
}
