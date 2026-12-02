using System;
using System.Collections.Generic;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 结果文本排版：把 〖N次〗 统计行理顺，避免在 〖0 次〗 中间断行、长号码串挤成一坨。
/// </summary>
public static class ResultFormat
{
	/// <summary>整理结果文本（幂等，可以重复调用）。</summary>
	public static string Tidy(string text)
	{
		if (string.IsNullOrEmpty(text)) return text;

		// 〖0次〗 中间加「词连接符」，iOS 就不会在 〖 和 0 之间换行
		text = text.Replace("〖", "〖\u2060").Replace("次〗", "\u2060次〗");

		StringBuilder sb = new StringBuilder(text.Length + 64);
		foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
		{
			string line = raw.TrimEnd();
			if (line.Length <= 46 || line.IndexOf("次〗", StringComparison.Ordinal) < 0)
			{
				sb.Append(line).Append('\n');
				continue;
			}

			// 找到统计前缀（〖…次〗: / 〖…次〗[百分比]:），后面是一串逗号分隔的值
			int colon = line.IndexOf(':', line.IndexOf("次〗", StringComparison.Ordinal));
			if (colon < 0)
			{
				sb.Append(line).Append('\n');
				continue;
			}
			string head = line.Substring(0, colon + 1);
			string rest = line.Substring(colon + 1).Trim();
			string tail = "";
			int paren = rest.LastIndexOf('(');
			if (paren > 0 && rest.EndsWith(")", StringComparison.Ordinal))
			{
				tail = rest.Substring(paren);
				rest = rest.Substring(0, paren).Trim().TrimEnd(',');
			}
			string[] vals = rest.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
			if (vals.Length <= 8)
			{
				sb.Append(head).Append(' ').Append(string.Join(", ", vals)).Append(tail).Append('\n');
				continue;
			}
			// 每行最多 8 个值，续行缩进，读起来是一块一块的
			sb.Append(head).Append(" ");
			for (int i = 0; i < vals.Length; i++)
			{
				if (i > 0) sb.Append(", ");
				sb.Append(vals[i].Trim());
				if ((i + 1) % 8 == 0 && i + 1 < vals.Length)
				{
					sb.Append(",\n    ");
				}
			}
			if (tail.Length > 0) sb.Append("  ").Append(tail);
			sb.Append('\n');
		}
		return sb.ToString().TrimEnd('\n');
	}
}
