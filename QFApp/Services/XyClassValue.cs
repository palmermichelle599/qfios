using System;

namespace QFApp.Services;

/// <summary>
/// 「号码 → 某公式类下的属性值」——对应源码 m_ListShuxingDA1Xy600[类][年偏移 + 号码]。
///
/// 这是验证/查询/批量/分组全部窗口的地基：命中判定就是
///   结果 == 下期该方向号码在本公式类下的属性值
///
/// 年变化（与源码 BaseData.cpp 59289 SetShuxingNianBianhua 一致）：
///   Flag = 0 → 固定，直接查基表（XyClassTables.Flat，源码 newByte600[25]）
///   Flag = 1 → 逐年换帧：帧 0 = 2020 鼠年，帧 r = 源码按 12 生肖轮转出来的第 r 帧
///              （肖位类 12 个值整体平移；家野类按生肖分组换值）
///   Flag = 2 → 甲子 60 年偏移：值 = newByte600[9][甲子偏移 + 号码]（1木 2水 3火 4土 5金）
///
/// 206 项属性值名/模/起始下标/标志在 MxyEngine.AttrClasses / MxyEngine.AttrNames。
/// 缺数据时返回 0 并通过 LastError / TryOf 给出「缺属性记录数据…」，不静默填默认值。
/// </summary>
public static class XyClassValue
{
	/// <summary>25 个类的类名。</summary>
	public static string[] Names => XyClassTables.Names;

	public static int Count => XyClassTables.Count;

	public static int ModOf(int cls) => XyClassTables.Mods[cls];

	public static string NameOf(int cls) => XyClassTables.Names[cls];

	/// <summary>该类在 206 项值名表里的起始下标。</summary>
	public static int StartOf(int cls) => MxyEngine.AttrClasses[cls].Start;

	/// <summary>该类年变化标志：0 固定 / 1 干支年变化 / 2 甲子变化。</summary>
	public static int FlagOf(int cls) => MxyEngine.AttrClasses[cls].Flag;

	/// <summary>最近一次取值的错误（空 = 正常）；缺数据时以「缺属性记录数据」开头。</summary>
	public static string LastError { get; private set; }

	public static int IndexOf(string name)
	{
		for (int i = 0; i < XyClassTables.Count; i++)
		{
			if (string.Equals(XyClassTables.Names[i], name, StringComparison.Ordinal)) return i;
		}
		return -1;
	}

	/// <summary>年份桶：0=鼠年 … 11=猪年（2020 鼠年 → 0）。</summary>
	public static int YearBucket(int year) => MxyEngine.YearBucket(year);

	/// <summary>
	/// 号码 ball 在第 cls 类、第 year 年的属性值（1..模数；0 表示取值失败，原因见 LastError）。
	/// 源码：nValue = m_ListShuxingDA1Xy600[cls][nPosGzN + ball]
	/// </summary>
	public static int Of(int cls, int ball, int year)
	{
		if (cls < 0 || cls >= XyClassTables.Count)
		{
			LastError = "属性类下标越界：" + cls;
			return 0;
		}
		if (ball < 1 || ball >= 50)
		{
			LastError = "号码越界：" + ball;
			return 0;
		}
		int v = MxyEngine.ClassValue(cls, ball, year);
		LastError = v > 0 ? "" : (MxyEngine.LastAttrError ?? MxyEngine.MissingAttrData);
		return v;
	}

	/// <summary>带错误文本的取值：返回 false 时 error 说明缺什么数据（不会静默返回默认值）。</summary>
	public static bool TryOf(int cls, int ball, int year, out int value, out string error)
	{
		value = Of(cls, ball, year);
		error = LastError;
		return value > 0;
	}

	/// <summary>
	/// 球模方式：号码 = 算术结果 % 49（0 补成 49），返回该号码在本类的属性值。
	/// 缺数据时抛 InvalidOperationException（「缺属性记录数据…」），不退化成号码/0。
	/// </summary>
	public static int OfResult(int result, int cls, int year) => MxyEngine.BallValue(result, cls, year);

	/// <summary>球模方式（按类名）；找不到类名抛异常。</summary>
	public static int OfResult(string className, int result, int year) => MxyEngine.BallValue(result, className, year);

	/// <summary>按类名查值。</summary>
	public static int Of(string className, int ball, int year)
	{
		int cls = IndexOf(className);
		if (cls < 0)
		{
			LastError = "未知属性类：" + className;
			return 0;
		}
		return Of(cls, ball, year);
	}

	/// <summary>类 + 值（1..模）→ 206 值下标；越界返回 -1。</summary>
	public static int IndexOfValue(int cls, int value) => MxyEngine.AttrValueIndex(cls, value);

	/// <summary>该类的第 value 个取值名（源码 m_NameSxValueDA1Xy[类起点 + 值 - 1]，206 项表）。</summary>
	public static string ValueName(int cls, int value, int year)
	{
		if (cls < 0 || cls >= XyClassTables.Count)
		{
			LastError = "属性类下标越界：" + cls;
			return "—";
		}
		if (value <= 0 || value > ModOf(cls)) return "—";
		return MxyEngine.AttrValueName(cls, value);
	}

	/// <summary>把号码在某类下的取值变成可读文本（直接查 206 项值名表）。</summary>
	public static string Describe(int cls, int ball, int year)
	{
		int v = Of(cls, ball, year);
		if (v <= 0) return "—";
		return ValueName(cls, v, year);
	}

	public static string AnimalName(int v)
	{
		string[] a = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
		return (v >= 1 && v <= 12) ? a[v - 1] : "—";
	}
}
