using System;

namespace QFApp.Services;

/// <summary>
/// 368 条自定属性 / 108 条自定参数的读取层（数据来自 XyTables，源是 清风逍遥 APK 的 assets/xy/*.json）。
///
/// 约定（已核验）：
///   · segments 每条 50 格，下标 = 号码 0..49，0 是空位
///   · bianHuan = 0 的属性只有 1 段（固定）
///   · bianHuan = 1 的属性有 12 段，第 0 段 = 鼠年，逐年 +1 平移
///   · 属性取值 1..mo，对应 AttrValueName 里该类自己的值名
/// </summary>
public static class XyAttr
{
	/// <summary>年份桶：0=鼠年，1=牛年 … 11=猪年（2020 鼠年 → 0）。</summary>
	public static int YearBucket(int year) => ((year - 2020) % 12 + 12) % 12;

	public static int Count => XyTables.AttrCount;

	public static string Name(int attr) => XyTables.AttrName[attr];

	public static int Mo(int attr) => XyTables.AttrMo[attr];

	public static bool IsYearVarying(int attr) => XyTables.AttrBianHuan[attr] != 0;

	/// <summary>某属性在某号码上的取值（1..mo；0 表示该号码无值）。</summary>
	public static int Value(int attr, int ball, int year)
	{
		if (attr < 0 || attr >= XyTables.AttrCount) return 0;
		if (ball < 0 || ball >= XyTables.SegLen) return 0;
		int seg = XyTables.AttrSegCount[attr] == 1 ? 0 : YearBucket(year);
		int idx = XyTables.AttrSegOffset[attr] + seg * XyTables.SegLen + ball;
		return XyTables.AttrSegments[idx];
	}

	/// <summary>把取值翻成值名（如 天地肖 的 天肖/地肖）。</summary>
	public static string ValueName(int attr, int value)
	{
		if (value <= 0 || attr < 0 || attr >= XyTables.AttrCount) return "—";
		int off = XyTables.AttrValueOffset[attr];
		int end = XyTables.AttrValueOffset[attr + 1];
		int idx = off + value - 1;
		return idx < end ? XyTables.AttrValueName[idx] : "—";
	}

	/// <summary>按名字找属性下标（找不到 -1）。</summary>
	public static int IndexOf(string name)
	{
		for (int i = 0; i < XyTables.AttrCount; i++)
		{
			if (string.Equals(XyTables.AttrName[i], name, StringComparison.Ordinal)) return i;
		}
		return -1;
	}

	// ---------- 自定参数（108 条，固定，不分年） ----------

	public static int ParamCount => XyTables.ParamCount;

	public static string ParamName(int param) => XyTables.ParamName[param];

	public static int ParamMo(int param) => XyTables.ParamMo[param];

	/// <summary>参数在某位置的取值：pos 0..5 = 一~六，6 = 特。</summary>
	public static int ParamValue(int param, int pos, int ball)
	{
		if (param < 0 || param >= XyTables.ParamCount) return 0;
		if (ball < 0 || ball >= XyTables.SegLen) return 0;
		return XyTables.ParamSegments[param * XyTables.SegLen + ball];
	}

	/// <summary>参数某位置的显示名（如下标 0 的「一半头」）。</summary>
	public static string ParamPosName(int param, int pos)
	{
		if (param < 0 || param >= XyTables.ParamCount) return "";
		return XyTables.ParamPosName[param * 7 + pos];
	}

	/// <summary>
	/// 扩展池条目（AllNames 下标，形如 属性×7 + 位置）的模数。
	/// 368 属性各用自己的 mo；108 参数同理。原版「属性决定结果模数」。
	/// </summary>
	public static int ModOfItem(int id)
	{
		if (id < 0) return 49;
		int a = id / 7;
		if (a < XyTables.AttrCount) return XyTables.AttrMo[a];
		int q = a - XyTables.AttrCount;
		if (q < XyTables.ParamCount) return XyTables.ParamMo[q];
		return 49;
	}

	// ---------- 组合成「属性 × 7 位置」的名字表 ----------

	private static readonly string[] CnPos = { "一", "二", "三", "四", "五", "六", "特" };

	private static string[] _allNames;

	/// <summary>
	/// 全部可选名字：368 属性 × 7 位置 + 108 参数 × 7 位置 = 3332 条。
	/// 命名形如「天地肖-一」「半头-特」。
	/// </summary>
	public static string[] AllNames
	{
		get
		{
			if (_allNames != null) return _allNames;
			string[] arr = new string[(XyTables.AttrCount + XyTables.ParamCount) * 7];
			int k = 0;
			for (int a = 0; a < XyTables.AttrCount; a++)
			{
				for (int p = 0; p < 7; p++) arr[k++] = XyTables.AttrName[a] + "-" + CnPos[p];
			}
			for (int q = 0; q < XyTables.ParamCount; q++)
			{
				for (int p = 0; p < 7; p++) arr[k++] = XyTables.ParamName[q] + "-" + CnPos[p];
			}
			_allNames = arr;
			return arr;
		}
	}

	/// <summary>
	/// 算一期的全部扩展取值，下标与 AllNames 对齐。
	/// balls 为落球序 6 平码 + 特码；sizeOrder=true 时平码先升序（D 类公式）。
	/// </summary>
	public static int[] Values(int[] balls, bool sizeOrder, int year)
	{
		int[] flat = new int[6];
		Array.Copy(balls, flat, 6);
		if (sizeOrder) Array.Sort(flat);

		int[] arr = new int[AllNames.Length];
		int k = 0;
		for (int a = 0; a < XyTables.AttrCount; a++)
		{
			for (int p = 0; p < 7; p++)
			{
				int ball = p < 6 ? flat[p] : balls[6];
				arr[k++] = Value(a, ball, year);
			}
		}
		for (int q = 0; q < XyTables.ParamCount; q++)
		{
			for (int p = 0; p < 7; p++)
			{
				int ball = p < 6 ? flat[p] : balls[6];
				arr[k++] = ParamValue(q, p, ball);
			}
		}
		return arr;
	}
}
