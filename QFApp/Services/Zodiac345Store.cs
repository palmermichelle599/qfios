using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 三肖/四肖/五肖统计结果的存档：每期一份文本，放在 XY\三肖统计\。
/// 开完奖后可以拿开奖特肖去对照，命中的肖加 ★（历史页负责渲染）。
/// </summary>
public static class Zodiac345Store
{
	public static string Dir
	{
		get
		{
			XyDirs.Ensure();
			string d = Path.Combine(XyDirs.Root, "三肖统计");
			try { Directory.CreateDirectory(d); } catch { }
			return d;
		}
	}

	/// <summary>存一份统计结果。文件名用「日期_期号」，同一期重复保存会覆盖。</summary>
	public static string Save(string qiText, string text)
	{
		try
		{
			string safe = (qiText ?? "").Replace("/", "-").Replace("\\", "-").Replace(":", "").Trim();
			if (safe.Length == 0) safe = DateTime.Now.ToString("yyyyMMdd-HHmm");
			string name = DateTime.Now.ToString("yyyyMMdd") + "_" + safe + ".txt";
			string path = Path.Combine(Dir, name);
			StringBuilder sb = new StringBuilder();
			sb.Append("期号=").Append(qiText ?? "").Append("\r\n");
			sb.Append("保存时间=").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
			sb.Append("----\r\n");
			sb.Append(text ?? "");
			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
			return path;
		}
		catch
		{
			return "";
		}
	}

	public sealed class Entry
	{
		public string Path = "";
		public string Qi = "";
		public string SavedAt = "";
		public string Text = "";
	}

	public static List<Entry> List()
	{
		List<Entry> list = new List<Entry>();
		try
		{
			if (!Directory.Exists(Dir)) return list;
			string[] files = Directory.GetFiles(Dir, "*.txt");
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);
			foreach (string f in files)
			{
				Entry e = new Entry { Path = f };
				string[] lines = File.ReadAllLines(f, Encoding.UTF8);
				foreach (string line in lines)
				{
					if (line.StartsWith("期号=", StringComparison.Ordinal)) e.Qi = line.Substring(3).Trim();
					else if (line.StartsWith("保存时间=", StringComparison.Ordinal)) e.SavedAt = line.Substring(5).Trim();
					else if (line == "----") continue;
					else e.Text += line + "\n";
				}
				list.Add(e);
			}
		}
		catch
		{
		}
		return list;
	}

	/// <summary>按开奖库找出某一期的特肖（特别号的生肖），找不到返回空。</summary>
	public static string SpecialZodiac(int period)
	{
		try
		{
			List<Draw> rows = DrawStore.Rows;
			for (int i = rows.Count - 1; i >= 0 && i >= rows.Count - 200; i--)
			{
				Draw d = rows[i];
				if (d.Period != period) continue;
				int year = 2026;
				if (!string.IsNullOrEmpty(d.Date) && d.Date.Length >= 4) int.TryParse(d.Date.Substring(0, 4), out year);
				int ball = d.Balls[6];
				string[] sxs = MxyEngine.ShengXiaoNames(year);
				int idx = MxyEngine.ShengXiaoOf(ball);
				if (sxs.Length >= 12 && idx >= 1) return sxs[idx - 1];
				return "";
			}
		}
		catch
		{
		}
		return "";
	}

	/// <summary>该期特码（开奖库没有返回 0）。</summary>
	/// <summary>料记录：存到 XY\三肖统计\料记录\NNN期.txt（与三肖统计分开）。</summary>
	public static string SaveMaterial(int period, string text)
	{
		try
		{
			string dir = System.IO.Path.Combine(XyDirs.Root, "三肖统计", "料记录");
			System.IO.Directory.CreateDirectory(dir);
			string path = System.IO.Path.Combine(dir, period + "期.txt");
			System.IO.File.WriteAllText(path, text ?? "", System.Text.Encoding.UTF8);
			return path;
		}
		catch
		{
			return "";
		}
	}
}
