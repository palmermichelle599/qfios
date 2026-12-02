using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 各窗口共用的「公式库」——XY/公式库 目录下的 .txt / .xyk。
/// 一个窗口存进去，别的窗口（批量、验证、分组…）都能在这里选出来用。
/// </summary>
public static class FormulaLibrary
{
	/// <summary>公式库根目录（不存在就建）。</summary>
	public static string Dir
	{
		get
		{
			XyDirs.Ensure();
			return XyDirs.LibDir;
		}
	}

	/// <summary>列出公式库文件（.txt/.xyk，递归，最近修改的在前）。</summary>
	public static List<string> Files()
	{
		List<string> list = new List<string>();
		try
		{
			if (!Directory.Exists(Dir)) return list;
			foreach (string f in Directory.GetFiles(Dir, "*.*", SearchOption.AllDirectories))
			{
				string ext = Path.GetExtension(f).ToLowerInvariant();
				if (ext == ".txt" || ext == ".xyk") list.Add(f);
			}
		}
		catch
		{
		}
		list.Sort(delegate (string a, string b)
		{
			try { return File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)); }
			catch { return string.CompareOrdinal(a, b); }
		});
		return list;
	}

	/// <summary>显示名：相对 公式库 的路径。</summary>
	public static string DisplayName(string path)
	{
		try
		{
			string root = Dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
			if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return path.Substring(root.Length);
		}
		catch
		{
		}
		return Path.GetFileName(path);
	}

	/// <summary>读成公式文本：.txt 原样；.xyk 转成一行一条公式。</summary>
	public static string LoadText(string path, out int bad)
	{
		bad = 0;
		if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
		try
		{
			if (path.EndsWith(".xyk", StringComparison.OrdinalIgnoreCase))
			{
				List<XyRec> recs = XyGongshiIo.ReadFile(path, out bad);
				StringBuilder sb = new StringBuilder();
				foreach (XyRec r in recs) sb.Append(XyGongshiIo.Text(r)).Append('\n');
				return sb.ToString();
			}
			return File.ReadAllText(path);
		}
		catch
		{
			return "";
		}
	}

	/// <summary>把文本存进公式库（追加），返回实际路径。</summary>
	public static string Save(string name, string text, bool append)
	{
		string file = Normalize(name);
		string path = Path.Combine(Dir, file);
		string dir = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
		if (append && File.Exists(path))
			File.AppendAllText(path, (text ?? "") + "\n");
		else
			File.WriteAllText(path, text ?? "");
		return path;
	}

	/// <summary>把用户输入的名字规整成安全的文件名（保留子目录，去掉非法字符）。</summary>
	public static string Normalize(string name)
	{
		string s = (name ?? "").Trim();
		if (s.Length == 0) s = "公式_" + DateTime.Now.ToString("MMdd_HHmmss");
		foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
		s = s.Replace('\\', '/');
		if (s.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || s.EndsWith(".xyk", StringComparison.OrdinalIgnoreCase))
			return s;
		return s + ".txt";
	}

	/// <summary>几行公式（界面提示用）。</summary>
	public static int CountLines(string text)
	{
		if (string.IsNullOrEmpty(text)) return 0;
		int n = 0;
		foreach (string l in text.Replace("\r", "").Split('\n'))
		{
			if (l.Trim().Length > 0) n++;
		}
		return n;
	}
}
