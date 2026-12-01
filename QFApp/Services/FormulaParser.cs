using System;
using System.Collections.Generic;

namespace QFApp.Services;

/// <summary>解析 MXY 的公式文本（查询结果、方案里的公式行都能吃）。</summary>
public static class FormulaParser
{
	public sealed class Formula
	{
		public int[] Terms;
		public int Const;
		public bool SizeOrder = true;   // [D…]=大小序, [L…]=落球序
		public string Tag = "";         // 例：肖位类 / 生肖类 / 单特类
		public int Mod;                 // 由 Tag 决定的模数；0 = 未指定（调用方回落）
	}

	/// <summary>
	/// 支持的行格式：
	///   [D单特类]期数合(009)+总分合(013)+特码合(013)+平六合(006)+01=45
	///   期数合+总分合+特码合+平六合+01
	/// </summary>
	public static List<Formula> Parse(string text, out int badLines)
	{
		List<Formula> list = new List<Formula>();
		badLines = 0;
		if (string.IsNullOrEmpty(text)) return list;

		foreach (string raw in text.Split('\n'))
		{
			string line = raw.Trim().TrimEnd('\r');
			if (line.Length == 0) continue;
			if (line.StartsWith("#") || line.StartsWith("方案")) continue;

			int eq = line.LastIndexOf('=');
			if (eq > 0 && eq < line.Length - 1)
			{
				string tail = line.Substring(eq + 1).Trim();
				int probe;
				if (int.TryParse(tail, out probe)) line = line.Substring(0, eq);
			}

			bool sizeOrder = true;
			string tagText = "";
			if (line.StartsWith("["))
			{
				int close = line.IndexOf(']');
				if (close > 0)
				{
					string tag = line.Substring(1, close - 1);
					if (tag.StartsWith("L")) sizeOrder = false;
					tagText = tag.Length > 1 ? tag.Substring(1) : "";
					line = line.Substring(close + 1);
				}
			}

			string[] parts = line.Split('+');
			List<int> terms = new List<int>();
			int constVal = 0;
			bool ok = true;
			foreach (string rawPart in parts)
			{
				string p = rawPart.Trim();
				if (p.Length == 0) continue;
				int paren = p.IndexOf('(');
				if (paren > 0) p = p.Substring(0, paren).Trim();

				int num;
				if (int.TryParse(p, out num))
				{
					constVal += num;
					continue;
				}
				int idx;
				if (!MxyEngine.TryIdx(p, out idx))
				{
					ok = false;
					break;
				}
				terms.Add(idx);
			}
			if (!ok || terms.Count == 0)
			{
				badLines++;
				continue;
			}
			Formula f = new Formula();
			f.Terms = terms.ToArray();
			f.Const = constVal;
			f.SizeOrder = sizeOrder;
			f.Tag = tagText;
			// 模数只由公式类决定（原版 nGongShiMo = 类的 m_nTotal）。没有类前缀就留 0，
			// 由调用方回落到界面上选择的模数；绝不能按首项属性去猜。
			f.Mod = MxyEngine.ModOfClass(tagText);
			list.Add(f);
		}
		return list;
	}
}
