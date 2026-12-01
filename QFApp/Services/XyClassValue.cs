using System;

namespace QFApp.Services;

/// <summary>
/// 「号码 → 某公式类下的属性值」——对应源码 m_ListShuxingDA1Xy600[类][年偏移 + 号码]。
///
/// 这是验证/查询/批量/分组全部窗口的地基：命中判定就是
///   结果 == 下期该方向号码在本公式类下的属性值
///
/// 年变化：
///   Ganzhi = 0 → 固定，直接查基表
///   Ganzhi = 1 → 逐年 +1 旋转（肖位类、家野类）
///   Ganzhi = 2 → 按甲子 60 年偏移（五行类）
/// </summary>
public static class XyClassValue
{
	/// <summary>25 个类的类名。</summary>
	public static string[] Names => XyClassTables.Names;

	public static int Count => XyClassTables.Count;

	public static int ModOf(int cls) => XyClassTables.Mods[cls];

	public static string NameOf(int cls) => XyClassTables.Names[cls];

	public static int IndexOf(string name)
	{
		for (int i = 0; i < XyClassTables.Count; i++)
		{
			if (string.Equals(XyClassTables.Names[i], name, StringComparison.Ordinal)) return i;
		}
		return -1;
	}

	/// <summary>年份桶：0=鼠年 … 11=猪年（2020 鼠年 → 0）。</summary>
	public static int YearBucket(int year) => ((year - 2020) % 12 + 12) % 12;

	/// <summary>
	/// 号码 ball 在第 cls 类、第 year 年的属性值（1..模数；0 表示该号码无值）。
	/// 源码：nValue = m_ListShuxingDA1Xy600[cls][nPosGzN + ball]
	/// </summary>
	public static int Of(int cls, int ball, int year)
	{
		if (cls < 0 || cls >= XyClassTables.Count) return 0;
		if (ball < 1 || ball >= 50) return 0;

		int mod = XyClassTables.Mods[cls];
		int baseVal = XyClassTables.Flat[cls * 50 + ball];
		int ganzhi = XyClassTables.Ganzhi[cls];

		if (ganzhi == 1)
		{
			// 逐年 +1 旋转
			if (baseVal == 0) return 0;
			return ((baseVal - 1 + YearBucket(year)) % mod + mod) % mod + 1;
		}
		if (ganzhi == 2)
		{
			// 五行：60 甲子偏移，取模 5 的标签顺序（0金 1木 2水 3火 4土）
			return MxyEngine.WuXing(ball, year) + 1;
		}
		return baseVal;
	}

	/// <summary>按类名查值。</summary>
	public static int Of(string className, int ball, int year)
	{
		int cls = IndexOf(className);
		return cls < 0 ? 0 : Of(cls, ball, year);
	}

	/// <summary>该类的第 value 个取值名（依赖 MxyEngine.Names 里对应的属性名表）。</summary>
	public static string ValueName(int cls, int value, int year)
	{
		if (value <= 0) return "—";
		// 用该类在当期的号码反查：找一个号码使其值为 value
		for (int n = 1; n <= 49; n++)
		{
			if (Of(cls, n, year) == value) return Describe(cls, n, year);
		}
		return value.ToString();
	}

	/// <summary>把号码在某类下的取值变成可读文本（用 81 属性里对应的那个名字的取值）。</summary>
	public static string Describe(int cls, int ball, int year)
	{
		int v = Of(cls, ball, year);
		if (v <= 0) return "—";
		switch (cls)
		{
			case 2: return "生肖" + v;                 // 01肖..12肖
			case 3: return AnimalName(v);              // 鼠..猪
			case 9: return MxyEngine.WuXingNames[v - 1];
			case 10: return new[] { "蓝波", "绿波", "红波" }[Math.Min(v - 1, 2)];
			default: return v.ToString("00");
		}
	}

	public static string AnimalName(int v)
	{
		string[] a = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
		return (v >= 1 && v <= 12) ? a[v - 1] : "—";
	}
}
