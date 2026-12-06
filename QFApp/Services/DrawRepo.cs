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
			Remote = "https://raw.githubusercontent.com/palmermichelle599/qfios-dl/main/q00011.txt",
			FetchUrl = DrawData.SourceXinAoMen,
		},
		new DrawType
		{
			Name = "香港官方",
			Asset = "qf/q00012.txt",
			Remote = "https://raw.githubusercontent.com/palmermichelle599/qfios-dl/main/q00012.txt",
			FetchUrl = DrawData.SourceXiangGang,
		},
		new DrawType
		{
			Name = "福彩官方",
			Asset = "qf/q00015.txt",
			Remote = "https://raw.githubusercontent.com/palmermichelle599/qfios-dl/main/q00015.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBBJHK1.txt",
		},
		new DrawType
		{
			Name = "老澳门私",
			Asset = "qf/q00014.txt",
			Remote = "https://raw.githubusercontent.com/palmermichelle599/qfios-dl/main/q00014.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBAMHK1.txt",
		},
		new DrawType
		{
			Name = "CC天六私",
			Asset = "qf/q00016.txt",
			Remote = "https://raw.githubusercontent.com/palmermichelle599/qfios-dl/main/q00016.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBCC1DHK1.txt",
			PeriodOffset = 866,
		},
		new DrawType
		{
			Name = "台湾官方",
			Asset = "qf/q00018.txt",
			Remote = "https://raw.githubusercontent.com/palmermichelle599/qfios-dl/main/q00018.txt",
			FetchUrl = "https://wuweicb9.com/kj/CBTWHK1.txt",
		},
		new DrawType
		{
			Name = "CC澳5",
			Asset = "qf/q00019.txt",
			Remote = "",
			FetchUrl = "https://cccpw.cc/api/result?cbid=CBMO5HK&page=1",
			IsCcPw = true,
			AutoRefreshSeconds = 60,
		},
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

		if (!AppMode.Online)
		{
			LastDetail = "离线模式：不联网更新，使用本地缓存/包内数据（在首页切到「在线」可更新）";
			return false;
		}

		if (!string.IsNullOrEmpty(t.FetchUrl))
		{
			string raw = (t.IsKl8 || t.IsCcPw) ? await DrawData.TryGetAsync(t.FetchUrl) : await DrawData.TryGetLatin1Async(t.FetchUrl);
			if (!string.IsNullOrEmpty(raw))
			{
				text = t.IsKl8 ? DrawData.ConvertKl8(raw) : (t.IsCcPw ? DrawData.ConvertCcCpw(raw) : DrawData.ConvertXinAoMen(raw));
				src = raw.Length + " 字节直连";
				if (string.IsNullOrEmpty(text)) src += "（转换失败）";
			}
			else if (!string.IsNullOrEmpty(DrawData.LastError))
			{
				src = "直连失败：" + DrawData.LastError;
			}
		}
		if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(t.Remote))
		{
			string s = await DrawData.TryGetAsync(t.Remote);
			if (!string.IsNullOrEmpty(s) && s.Length > 1000)
			{
				text = s;
				src = "仓库文件";
			}
		}
		if (string.IsNullOrEmpty(text))
		{
			LastDetail = "更新失败：" + (src.Length > 0 ? src : "没有可用的数据源（网络不通）");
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
			return false;
		}
		try
		{
			await File.WriteAllTextAsync(LocalPath(t), ToRecordFormat(text));
			DrawData.LastSource = t.Name;
			return true;
		}
		catch (Exception ex)
		{
			LastDetail = "写缓存失败：" + ex.Message;
			return false;
		}
	}
}
