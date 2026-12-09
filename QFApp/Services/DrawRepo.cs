using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace QFApp.Services;

/// <summary>一个彩种：名字 + 包内随附数据 + 远端更新地址。</summary>
public sealed class DrawType
{
	public string Name = "";
	public string Asset = "";        // 例 "qf/q00011.txt"
	public string Remote = "";       // 仓库里的原始文件
	public string FetchUrl = "";     // 直连数据源（可选，需要转换的留空）
	public bool IsCcPw;                // CC彩票网 JSON 接口
	/// <summary>自动更新间隔（秒），0 = 不自动。5 分钟一期的彩种填 60。</summary>
	public int AutoRefreshSeconds;

	/// <summary>本彩种开奖时间（补星/自动更新用）：默认 21:36</summary>
	public int StarHour = 21;
	public int StarMinute = 36;
	public bool IsKl8;                // 快乐8：官方接口返回 JSON
	public bool IsCustom;              // 用户导入的彩种（Asset 是绝对路径）
	/// <summary>期号偏移：显示期号 = 源期号 + 偏移（对齐网站上的期号）。</summary>
	public int PeriodOffset;

	/// <summary>本地缓存文件名。</summary>
	public string CacheName
	{
		get { return Path.GetFileName(Asset); }
	}
}

/// <summary>
/// 彩种表 + 各彩种数据加载/缓存。
/// 目前两个彩种的数据都在安装包里，格式统一为「日期 期号 7个号码」。
/// </summary>
public static class DrawRepo
{
	public static readonly List<DrawType> Types = new List<DrawType>
	{
		new DrawType
		{
			Name = "新澳门私",
			Asset = "qf/q00011.txt",
			Remote = "https://raw.githubusercontent.com/xiaobosjds/qfios-dl/main/q00011.txt",
			FetchUrl = DrawData.SourceXinAoMen,
		},
		new DrawType
		{
			Name = "香港官方",
			Asset = "qf/q00012.txt",
			Remote = "https://raw.githubusercontent.com/xiaobosjds/qfios-dl/main/q00012.txt",
			FetchUrl = DrawData.SourceXiangGang,
		},
		new DrawType
		{
			Name = "福彩官方",
			Asset = "qf/q00015.txt",
			Remote = "https://raw.githubusercontent.com/xiaobosjds/qfios-dl/main/q00015.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBBJHK1.txt",
		},
		new DrawType
		{
			Name = "老澳门私",
			Asset = "qf/q00014.txt",
			Remote = "https://raw.githubusercontent.com/xiaobosjds/qfios-dl/main/q00014.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBAMHK1.txt",
		},
		new DrawType
		{
			Name = "CC天六私",
			Asset = "qf/q00016.txt",
			Remote = "https://raw.githubusercontent.com/xiaobosjds/qfios-dl/main/q00016.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBCC1DHK1.txt",
			PeriodOffset = 866,
			StarHour = 22,
			StarMinute = 5,
		},
		new DrawType
		{
			Name = "台湾官方",
			Asset = "qf/q00018.txt",
			Remote = "https://raw.githubusercontent.com/xiaobosjds/qfios-dl/main/q00018.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBTWHK1.txt",
		},
		// CC澳5 已按用户要求下线（2026-12-07）：数据源是 5 分钟一期的快盘，期号口径和别的彩种不同，
		// 且用户不再需要。代码里的 IsCcPw 分支保留，将来要恢复只需把这段加回来。
	};

	private static string CustomFile
	{
		get
		{
			string dir = Microsoft.Maui.Storage.FileSystem.AppDataDirectory;
			Directory.CreateDirectory(dir);
			return Path.Combine(dir, "custom_types.json");
		}
	}

	/// <summary>把用户导入的彩种登记进来（并持久化）。</summary>
	public static DrawType AddCustom(string name, string filePath)
	{
		DrawType t = new DrawType { Name = name, Asset = filePath, IsCustom = true };
		Types.Add(t);
		SaveCustom();
		return t;
	}

	private static void SaveCustom()
	{
		try
		{
			List<string[]> list = new List<string[]>();
			foreach (DrawType t in Types) if (t.IsCustom) list.Add(new[] { t.Name, t.Asset });
			File.WriteAllText(CustomFile, System.Text.Json.JsonSerializer.Serialize(list));
		}
		catch
		{
		}
	}

	/// <summary>启动时恢复用户导入的彩种。</summary>
	public static void LoadCustom()
	{
		try
		{
			string f = CustomFile;
			if (!File.Exists(f)) return;
			List<string[]> list = System.Text.Json.JsonSerializer.Deserialize<List<string[]>>(File.ReadAllText(f));
			if (list == null) return;
			foreach (string[] it in list)
			{
				if (it == null || it.Length < 2) continue;
				if (File.Exists(it[1]) && !Types.Exists(x => x.Name == it[0]))
					Types.Add(new DrawType { Name = it[0], Asset = it[1], IsCustom = true });
			}
		}
		catch
		{
		}
	}

	/// <summary>记住当前彩种（下次启动恢复）。</summary>
	public static void SaveCurrent()
	{
		try
		{
			if (Current >= 0 && Current < Types.Count)
				Microsoft.Maui.Storage.Preferences.Set("draw_type_name", Types[Current].Name);
		}
		catch
		{
		}
	}

	/// <summary>启动时恢复上次的彩种。</summary>
	public static void RestoreCurrent()
	{
		try
		{
			string name = Microsoft.Maui.Storage.Preferences.Get("draw_type_name", "");
			if (string.IsNullOrEmpty(name)) return;
			for (int i = 0; i < Types.Count; i++)
			{
				if (Types[i].Name == name) { Current = i; return; }
			}
		}
		catch
		{
		}
	}

	/// <summary>当前彩种下标。</summary>
	public static int Current;

	public static DrawType Cur
	{
		get { return Types[Math.Max(0, Math.Min(Current, Types.Count - 1))]; }
	}

	public static string LocalPath(DrawType t)
	{
		// 和桌面版一样放在 XY\开奖数据\新澳门记录.txt / 香港彩记录.txt
		try
		{
			Services.XyDirs.Ensure();
			return Path.Combine(Services.XyDirs.DrawDir, t.Name + "记录.txt");
		}
		catch
		{
			return Path.Combine(FileSystem.AppDataDirectory, t.CacheName);
		}
	}

	/// <summary>把数据整理成桌面版开奖记录格式：日期 期号 7个号码（空格分隔，一行一期）。</summary>
	public static string ToRecordFormat(string text)
	{
		if (string.IsNullOrEmpty(text)) return "";
		System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
		foreach (string raw in text.Replace("\r", "").Split('\n'))
		{
			string line = raw.Trim();
			if (line.Length < 12) continue;
			string[] p = line.Replace(',', ' ').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (p.Length < 9) continue;
			if (p[0].Length < 8) continue;
			int v;
			if (!int.TryParse(p[1], out v)) continue;
			bool ok = true;
			for (int i = 2; i < 9; i++) if (!int.TryParse(p[i], out v)) { ok = false; break; }
			if (!ok) continue;
			sb.Append(p[0]).Append(' ').Append(p[1]);
			for (int i = 2; i < 9; i++) sb.Append(' ').Append(p[i]);
			sb.Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>读当前彩种数据：本地缓存优先，其次包内。</summary>
	public static async Task<string> LoadAsync()
	{
		DrawType t = Cur;
		if (t != null && t.IsCustom && File.Exists(t.Asset))
		{
			try { return await File.ReadAllTextAsync(t.Asset); } catch { }
		}
		try
		{
			string p = LocalPath(t);
			if (File.Exists(p))
			{
				string s = await File.ReadAllTextAsync(p);
				if (s != null && s.Length > 500) return s;
			}
		}
		catch
		{
		}
		try
		{
			using Stream stream = await FileSystem.OpenAppPackageFileAsync(t.Asset);
			using StreamReader reader = new StreamReader(stream);
			string builtin = await reader.ReadToEndAsync();
			// 把包内数据落到 XY\开奖数据\xxx记录.txt，和桌面版目录一致（用户可直接替换）
			try
			{
				string p = LocalPath(t);
				string dir = Path.GetDirectoryName(p);
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
				await File.WriteAllTextAsync(p, ToRecordFormat(builtin));
			}
			catch
			{
			}
			return builtin;
		}
		catch
		{
			return "";
		}
	}

	/// <summary>最近一次更新的诊断信息（界面直接显示，便于定位「为什么没更新」）。</summary>
	public static string LastDetail = "";

	/// <summary>
	/// 最近一次更新失败时给用户看的多行说明：失败原因 + 尝试过的地址。
	/// 成功时清空。历史页顶部的红字直接显示这一段，不再静默失败。
	/// </summary>
	public static string LastFailText = "";

	/// <summary>本次更新尝试过的地址（顺序即尝试顺序）。</summary>
	public static readonly List<string> LastTried = new List<string>();

	private static string _lastLogKey = "";
	private static DateTime _lastLogAt = DateTime.MinValue;

	/// <summary>联网更新当前彩种；有新数据返回 true。</summary>
	/// <summary>把所有彩种都更新一遍（新澳、香港…），启动时调用。</summary>
	public static async Task<int> UpdateAllAsync()
	{
		int changed = 0;
		int keep = Current;
		for (int i = 0; i < Types.Count; i++)
		{
			try
			{
				Current = i;
				if (await UpdateAsync()) changed++;
			}
			catch
			{
			}
		}
		Current = keep;
		return changed;
	}

	public static async Task<bool> UpdateAsync()
	{
		DrawType t = Cur;
		string text = null;
		string src = "";
		DrawData.LastError = "";
		LastTried.Clear();
		LastFailText = "";
		// 每个源「为什么没成」的原因，失败时整段丢给界面
		List<string> notes = new List<string>();

		if (!AppMode.Online)
		{
			LastDetail = "离线模式：不联网更新，使用本地缓存/包内数据（在首页切到「在线」可更新）";
			LastFailText = "离线模式，没有联网刷新。";
			return false;
		}

		// 1) 直连源：网站原始文件，格式变了/网站挂了都只能现场转换
		if (!string.IsNullOrEmpty(t.FetchUrl))
		{
			DrawData.LastError = "";
			string raw = (t.IsKl8 || t.IsCcPw) ? await DrawData.TryGetAsync(t.FetchUrl) : await DrawData.TryGetLatin1Async(t.FetchUrl);
			LastTried.Add(t.FetchUrl);
			if (!string.IsNullOrEmpty(raw))
			{
				text = Convert(t, raw);
				if (!string.IsNullOrEmpty(text)) src = raw.Length + " 字节直连";
				else notes.Add(t.FetchUrl + " → 拿到 " + raw.Length + " 字节，但解析不出开奖记录（源站格式变了？首行：" + FirstLine(raw) + "）");
			}
			else
			{
				notes.Add(t.FetchUrl + " → " + (string.IsNullOrEmpty(DrawData.LastError) ? "没有返回内容" : DrawData.LastError));
			}
		}

		// 2) 仓库文件 + 3) 国内镜像（手机直连 GitHub 常常取不到，多给一条路）
		if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(t.Remote))
		{
			string[] cands = new[] { t.Remote, MirrorOf(t.Remote) };
			for (int i = 0; i < cands.Length; i++)
			{
				string url = cands[i];
				if (string.IsNullOrEmpty(url)) continue;
				if (i > 0 && string.Equals(url, cands[0], StringComparison.OrdinalIgnoreCase)) continue;
				DrawData.LastError = "";
				string s = await DrawData.TryGetAsync(url);
				LastTried.Add(url);
				if (!string.IsNullOrEmpty(s) && s.Length > 1000)
				{
					text = s;
					src = i == 0 ? "仓库文件" : "国内镜像";
					break;
				}
				notes.Add(url + " → " + (string.IsNullOrEmpty(DrawData.LastError) ? "内容过短" : DrawData.LastError));
			}
		}
		if (string.IsNullOrEmpty(text))
		{
			LastDetail = "更新失败：没有拿到可用的开奖数据";
			LastFailText = BuildFailText(t, notes);
			LogFail(t, notes);
			return false;
		}

		int lines = 0;
		string latest = "?";
		foreach (string line0 in text.Split('\n'))
		{
			string s = line0.Trim();
			if (s.Length < 8) continue;
			lines++;
			latest = s;
		}
		LastDetail = src + " · " + lines + " 行 · 最新 " + latest.Substring(0, Math.Min(20, latest.Length));

		string old = "";
		try
		{
			string p = LocalPath(t);
			if (File.Exists(p)) old = await File.ReadAllTextAsync(p);
		}
		catch
		{
		}
		if (string.IsNullOrEmpty(old))
		{
			// 本地还没有缓存：拿包内自带当底稿，免得直连源的历史比包内短
			try
			{
				using Stream stream = await FileSystem.OpenAppPackageFileAsync(t.Asset);
				using StreamReader reader = new StreamReader(stream);
				old = await reader.ReadToEndAsync();
			}
			catch
			{
			}
		}
		// 合并而不是整份替换：直连源只带近十几年，直接覆盖会丢老历史
		text = DrawData.Merge(old, text);
		if (old == text)
		{
			LastDetail = "已是最新（" + LastDetail + "）";
			LastFailText = "";
			return false;
		}
		try
		{
			await File.WriteAllTextAsync(LocalPath(t), ToRecordFormat(text));
			DrawData.LastSource = t.Name;
			LastFailText = "";
			return true;
		}
		catch (Exception ex)
		{
			LastDetail = "写缓存失败：" + ex.Message;
			LastFailText = "写本地开奖记录失败：" + ex.Message + "\n文件：" + LocalPath(t) + "（已写入 XY\\崩溃日志.txt）";
			LogFail(t, new List<string> { "写 " + LocalPath(t) + " 失败：" + ex.Message });
			return false;
		}
	}

	/// <summary>
	/// 把数据源原文转成 App 的记录格式。先用各彩种的正规转换（CSV/JSON）；
	/// 源站一旦改成「2026-12-07,{0341期} 28 01 … ★04」这种逍遥格式，正规转换会整份丢弃，
	/// 这里退回 DrawStore.Parse（Digits 提取数字，能吃 {0341期}/★04），避免「拿到了数据却用不上」。
	/// </summary>
	private static string Convert(DrawType t, string raw)
	{
		string text = null;
		try
		{
			text = t.IsKl8 ? DrawData.ConvertKl8(raw) : (t.IsCcPw ? DrawData.ConvertCcCpw(raw) : DrawData.ConvertXinAoMen(raw));
		}
		catch
		{
			text = null;
		}
		if (!string.IsNullOrEmpty(text)) return text;
		try
		{
			List<Draw> rows = DrawStore.Parse(raw.Replace('\t', ' '));
			if (rows.Count >= 100) return DrawStore.ToText(rows);
		}
		catch
		{
		}
		return null;
	}

	/// <summary>仓库文件的国内镜像（手机直连 GitHub 常失败）。</summary>
	private static string MirrorOf(string url)
	{
		if (string.IsNullOrEmpty(url)) return "";
		if (url.IndexOf("ghproxy", StringComparison.OrdinalIgnoreCase) >= 0) return "";
		return "https://ghproxy.net/" + url;
	}

	private static string FirstLine(string text)
	{
		try
		{
			foreach (string line0 in text.Replace("\r", "").Split('\n'))
			{
				string s = line0.Trim();
				if (s.Length == 0) continue;
				return s.Length > 40 ? s.Substring(0, 40) : s;
			}
		}
		catch
		{
		}
		return "";
	}

	/// <summary>失败说明（人话 + 具体地址），历史页顶部红字直接显示这一段。</summary>
	private static string BuildFailText(DrawType t, List<string> notes)
	{
		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		sb.Append("刷新开奖数据失败（").Append(t.Name).Append("）：");
		if (notes == null || notes.Count == 0)
		{
			sb.Append("这个彩种没有配置数据源。");
		}
		else
		{
			sb.Append("\n").Append(notes[0]);
			for (int i = 1; i < notes.Count; i++) sb.Append("\n").Append(notes[i]);
		}
		sb.Append("\n尝试的地址：");
		if (LastTried.Count == 0) sb.Append("（无）");
		else
		{
			for (int i = 0; i < LastTried.Count; i++)
			{
				if (i > 0) sb.Append(" ；");
				sb.Append(LastTried[i]);
			}
		}
		sb.Append("\n明细已写入 XY\\崩溃日志.txt");
		return sb.ToString();
	}

	/// <summary>把失败原因追加到 XY\崩溃日志.txt（同一个原因 10 分钟内只记一次，避免每分钟刷新刷屏）。</summary>
	private static void LogFail(DrawType t, List<string> notes)
	{
		try
		{
			string first = (notes != null && notes.Count > 0) ? notes[0] : "";
			string key = (t != null ? t.Name : "") + "|" + first;
			DateTime now = DateTime.Now;
			if (key == _lastLogKey && (now - _lastLogAt).TotalMinutes < 10) return;
			_lastLogKey = key;
			_lastLogAt = now;

			XyDirs.Ensure();
			string path = Path.Combine(XyDirs.Root, "崩溃日志.txt");
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss")).Append("  [开奖更新失败] ")
			  .Append(t != null ? t.Name : "").Append("\r\n");
			if (notes != null)
			{
				foreach (string n in notes) sb.Append("    ").Append(n).Append("\r\n");
			}
			sb.Append("    尝试地址：").Append(LastTried.Count == 0 ? "（无）" : string.Join(" ; ", LastTried.ToArray())).Append("\r\n\r\n");
			File.AppendAllText(path, sb.ToString());
		}
		catch
		{
		}
	}

	// ---------- 按需抓单期（历史页「填期号 → 抓取」用） ----------

	/// <summary>抓一期开奖的结果。</summary>
	public sealed class FetchResult
	{
		public bool Ok;
		public Draw Draw;
		/// <summary>成功 = 抓到哪一期、号码是什么；失败 = 原因（网络 / 源站没有这一期 / 解析失败），含尝试过的地址。</summary>
		public string Message = "";
	}

	/// <summary>最近一次抓取用的是哪个地址（界面/日志排查用）。</summary>
	public static string LastFetchSource = "";

	/// <summary>
	/// 按（年份, 期号）去开奖源抓那一期：源站没有「单期查询」接口，只能把整份记录拉回来再筛。
	/// 年份必须一起比，否则会抓到往年同号的 342 期。
	/// 抓到了就 DrawStore.SaveDrawAsync 落盘（XY\开奖数据\xxx记录.txt），下次打开还在；
	/// 抓不到返回失败原因，绝不伪造数据。
	/// </summary>
	public static async Task<FetchResult> FetchPeriodAsync(int period, int year)
	{
		FetchResult r = new FetchResult();
		DrawType t = Cur;
		LastTried.Clear();
		LastFailText = "";
		LastFetchSource = "";

		if (period <= 0 || period > 999)
		{
			r.Message = "期号填得不对，填 1~999 的数字，比如 342。";
			LastFailText = r.Message;
			return r;
		}
		if (!AppMode.Online)
		{
			r.Message = "现在是离线模式，抓不了。回首页切到「在线」再试。";
			LastFailText = r.Message;
			return r;
		}

		List<string> notes = new List<string>();
		List<Draw> rows = null;
		try
		{
			rows = await PullRowsAsync(t, notes);
		}
		catch (Exception ex)
		{
			notes.Add("拉取异常：" + ex.GetType().Name + " " + ex.Message);
		}

		if (rows == null || rows.Count == 0)
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			sb.Append("抓取失败：没有任何数据源返回开奖记录。");
			foreach (string n in notes) sb.Append("\n").Append(n);
			sb.Append("\n尝试的地址：").Append(LastTried.Count == 0 ? "（无）" : string.Join(" ；", LastTried.ToArray()));
			sb.Append("\n明细已写入 XY\\崩溃日志.txt");
			r.Message = sb.ToString();
			LastFailText = r.Message;
			LogFail(t, notes);
			return r;
		}

		int off = t != null ? t.PeriodOffset : 0;
		Draw hit = null;
		foreach (Draw d in rows)
		{
			if (d == null) continue;
			if (DrawYearOf(d) != year) continue;          // 年份必须对，否则会拿到去年同号的期
			if (d.Period + off != period) continue;
			hit = d;
			break;
		}

		Draw newest = DrawStore.Latest(rows);
		if (hit == null)
		{
			// 源站自己都没有这一期 —— 如实说，绝不编一条填进去
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			sb.Append("源站没有 ").Append(year).Append(" 年第 ").Append(period).Append(" 期（解析出 ").Append(rows.Count).Append(" 期记录");
			if (newest != null)
				sb.Append("，最新是 ").Append(newest.Date).Append(" 第 ").Append(newest.Period + off).Append(" 期");
			sb.Append("）。");
			sb.Append("\n来源：").Append(string.IsNullOrEmpty(LastFetchSource) ? "?" : LastFetchSource);
			sb.Append("\n等源站出了这一期再抓；明细已写入 XY\\崩溃日志.txt");
			r.Message = sb.ToString();
			LastFailText = r.Message;
			List<string> n2 = new List<string> { "源站没有 " + year + " 年第 " + period + " 期（共 " + rows.Count + " 期，最新 " + (newest != null ? newest.Date + " 第" + (newest.Period + off) : "?") + " 期）" };
			LogFail(t, n2);
			return r;
		}

		bool saved = await DrawStore.SaveDrawAsync(hit);
		r.Ok = true;
		r.Draw = hit;
		r.Message = "已抓到 " + DrawYearOf(hit) + " 年第 " + (hit.Period + off) + " 期（" + hit.Date + "）："
			+ BallText(hit)
			+ (saved ? "　已写入开奖库" : "　（写入开奖库失败，重启后可能丢）");
		if (!saved) LastFailText = "抓到了第 " + (hit.Period + off) + " 期，但写本地开奖记录失败（XY\\开奖数据 目录不可写？）";
		return r;
	}

	/// <summary>把 7 个号码排成「01 02 03 04 05 06 + 07」，历史页确认用。</summary>
	private static string BallText(Draw d)
	{
		try
		{
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			int n = d.BallCount > 0 && d.BallCount <= d.Balls.Length ? d.BallCount : 7;
			for (int i = 0; i < n; i++)
			{
				if (n == 7 && i == 6) sb.Append(" + ");
				else if (i > 0) sb.Append(' ');
				sb.Append(d.Balls[i].ToString("00"));
			}
			return sb.ToString();
		}
		catch
		{
			return "";
		}
	}

	private static int DrawYearOf(Draw d)
	{
		int y = 0;
		try
		{
			if (d != null && !string.IsNullOrEmpty(d.Date) && d.Date.Length >= 4) int.TryParse(d.Date.Substring(0, 4), out y);
		}
		catch
		{
		}
		if (y < 1900 || y > 3000) y = DateTime.Now.Year;
		return y;
	}

	/// <summary>
	/// 逐个数据源把整份开奖记录拉回来并解析成 Draw 列表（第一个成功的就返回）。
	/// 顺序：直连源（需转换）→ 仓库文件 → 国内镜像。
	/// </summary>
	private static async Task<List<Draw>> PullRowsAsync(DrawType t, List<string> notes)
	{
		List<string> urls = new List<string>();
		List<bool> convert = new List<bool>();
		if (!string.IsNullOrEmpty(t.FetchUrl))
		{
			urls.Add(t.FetchUrl);
			convert.Add(true);
		}
		if (!string.IsNullOrEmpty(t.Remote))
		{
			urls.Add(t.Remote);
			convert.Add(false);
			string mirror = MirrorOf(t.Remote);
			if (!string.IsNullOrEmpty(mirror))
			{
				urls.Add(mirror);
				convert.Add(false);
			}
		}
		for (int i = 0; i < urls.Count; i++)
		{
			string url = urls[i];
			DrawData.LastError = "";
			LastTried.Add(url);
			string raw;
			if (convert[i]) raw = (t.IsKl8 || t.IsCcPw) ? await DrawData.TryGetAsync(url) : await DrawData.TryGetLatin1Async(url);
			else raw = await DrawData.TryGetAsync(url);
			if (string.IsNullOrEmpty(raw))
			{
				notes.Add(url + " → " + (string.IsNullOrEmpty(DrawData.LastError) ? "没有返回内容" : DrawData.LastError));
				continue;
			}
			string text = convert[i] ? Convert(t, raw) : raw;
			List<Draw> rows = string.IsNullOrEmpty(text) ? new List<Draw>() : DrawStore.Parse(text);
			if (rows.Count == 0)
			{
				notes.Add(url + " → 拿到 " + raw.Length + " 字节，但解析不出开奖记录（源站格式变了？首行：" + FirstLine(raw) + "）");
				continue;
			}
			LastFetchSource = url;
			return rows;
		}
		return null;
	}
}
