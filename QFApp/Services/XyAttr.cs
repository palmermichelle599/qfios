using System;
using System.IO;
using System.Text;

namespace QFApp.Services;

/// <summary>
/// 368 条自定属性 / 108 条自定参数的读取层。
///
/// 数据来源（按优先级，见 XyAttrJson.cs）：
///   ① 程序集内嵌的 属性.json / 参数.json（Resources\Raw\qf\ 下那两份，csproj 以 EmbeddedResource 打包）；
///   ② 应用包内文件 qf/属性.json（电脑版是 exe 旁的 Raw\qf\）；
///   ③ 内置生成表 XyTables（同一份 JSON 的编译期常量，永远可用）。
/// ①/② 结构不对或条数不符时整份丢弃回退 ③，不会半份生效；当前用的是哪份见 <see cref="Source"/> / <see cref="LoadState"/>。
///
/// 约定（已核验）：
///   · segments 每条 50 格，下标 = 号码 0..49，0 是空位
///   · bianHuan = 0 的属性只有 1 段（固定）
///   · bianHuan = 1 的属性有 12 段，第 0 段 = 鼠年，逐年 +1 平移
///   · 属性取值 1..mo，对应 AttrValueName 里该类自己的值名
/// </summary>
public static class XyAttr
{
	/// <summary>csproj 里给 属性.json / 参数.json 指定的 EmbeddedResource LogicalName。</summary>
	public const string AttrResName = "Xy.AttrTable.json";
	public const string ParamResName = "Xy.ParamTable.json";

	/// <summary>应用包内相对路径（MauiAsset 的 LogicalName / 电脑版 Raw 目录下的相对路径）。</summary>
	public const string AttrAssetName = "qf/属性.json";
	public const string ParamAssetName = "qf/参数.json";

	private static readonly object Sync = new object();
	private static XyAttrData _data;
	private static string _state = "";

	/// <summary>当前表（首次访问时按 ①→②→③ 解析一次）。</summary>
	public static XyAttrData Data
	{
		get
		{
			XyAttrData d = _data;
			if (d != null) return d;
			lock (Sync)
			{
				if (_data == null) _data = Resolve();
				return _data;
			}
		}
	}

	/// <summary>数据来源：builtin / json:embedded / json:package / json:file:…</summary>
	public static string Source { get { return Data.Source; } }

	/// <summary>加载过程说明（回退原因也写在这里，自检/日志用）。</summary>
	public static string LoadState
	{
		get
		{
			XyAttrData d = Data;
			return _state;
		}
	}

	/// <summary>丢掉已解析的表，下次访问重新按 ①→②→③ 解析（导入/替换数据后调用）。</summary>
	public static void Reload()
	{
		lock (Sync)
		{
			_data = null;
			_state = "";
			_allNames = null;
		}
	}

	/// <summary>
	/// 直接从两个 JSON 文件装上表（校验台架/导入用）。返回 false 时 message 说明原因，当前表不变。
	/// </summary>
	public static bool TryLoadFromFiles(string attrJsonPath, string paramJsonPath, out string message)
	{
		try
		{
			if (!File.Exists(attrJsonPath)) { message = "找不到 " + attrJsonPath; return false; }
			if (!File.Exists(paramJsonPath)) { message = "找不到 " + paramJsonPath; return false; }
			string aj = File.ReadAllText(attrJsonPath, new UTF8Encoding(false, true));
			string pj = File.ReadAllText(paramJsonPath, new UTF8Encoding(false, true));
			XyAttrData d = XyAttrData.FromJson(aj, pj, "json:file:" + attrJsonPath);
			lock (Sync)
			{
				_data = d;
				_state = "已从文件装入 " + attrJsonPath;
			}
			message = "属性 " + d.AttrCount + " 条 / 参数 " + d.ParamCount + " 条";
			return true;
		}
		catch (Exception ex)
		{
			message = ex.Message;
			return false;
		}
	}

	private static XyAttrData Resolve()
	{
		StringBuilder why = new StringBuilder();

		// ① 内嵌 JSON（iOS/电脑版都有，打包进程序集，最稳）
		string aj = XyAttrData.ReadEmbedded(AttrResName);
		string pj = XyAttrData.ReadEmbedded(ParamResName);
		if (aj != null && pj != null)
		{
			try
			{
				XyAttrData d = XyAttrData.FromJson(aj, pj, "json:embedded");
				_state = "内嵌 " + AttrResName + " / " + ParamResName + " → 属性 " + d.AttrCount + " 条、参数 " + d.ParamCount + " 条";
				return d;
			}
			catch (Exception ex)
			{
				why.Append("内嵌 JSON 解析失败（").Append(ex.Message).Append("）；");
			}
		}
		else
		{
			why.Append("程序集里没有内嵌 ").Append(AttrResName).Append('/').Append(ParamResName).Append("；");
		}

		// ② 应用包内的 qf/属性.json（电脑版 exe 旁的 Raw\qf\，或 iOS 的 MauiAsset）
		aj = XyAttrData.ReadPackageFile(AttrAssetName);
		pj = XyAttrData.ReadPackageFile(ParamAssetName);
		if (aj != null && pj != null)
		{
			try
			{
				XyAttrData d = XyAttrData.FromJson(aj, pj, "json:package:" + AttrAssetName);
				_state = "包内 " + AttrAssetName + " / " + ParamAssetName + " → 属性 " + d.AttrCount + " 条、参数 " + d.ParamCount + " 条";
				return d;
			}
			catch (Exception ex)
			{
				why.Append("包内 JSON 解析失败（").Append(ex.Message).Append("）；");
			}
		}
		else
		{
			why.Append("包内找不到 ").Append(AttrAssetName).Append('/').Append(ParamAssetName).Append("；");
		}

		// ③ 兜底：内置生成表
		why.Append("回退到内置 XyTables（属性 ").Append(XyTables.AttrCount).Append(" 条、参数 ").Append(XyTables.ParamCount).Append(" 条）");
		_state = why.ToString();
		return XyAttrData.Builtin();
	}

	/// <summary>年份桶：0=鼠年，1=牛年 … 11=猪年（2020 鼠年 → 0）。</summary>
	public static int YearBucket(int year) => ((year - 2020) % 12 + 12) % 12;

	public static int Count => Data.AttrCount;

	public static string Name(int attr) => Data.AttrName[attr];

	public static int Mo(int attr) => Data.AttrMo[attr];

	public static bool IsYearVarying(int attr) => Data.AttrBianHuan[attr] != 0;

	/// <summary>某属性在某号码上的取值（1..mo；0 表示该号码无值）。</summary>
	public static int Value(int attr, int ball, int year)
	{
		XyAttrData d = Data;
		if (attr < 0 || attr >= d.AttrCount) return 0;
		if (ball < 0 || ball >= d.SegLen) return 0;
		int seg = d.AttrSegCount[attr] == 1 ? 0 : YearBucket(year);
		int idx = d.AttrSegOffset[attr] + seg * d.SegLen + ball;
		return d.AttrSegments[idx];
	}

	/// <summary>把取值翻成值名（如 天地肖 的 天肖/地肖）。</summary>
	public static string ValueName(int attr, int value)
	{
		XyAttrData d = Data;
		if (value <= 0 || attr < 0 || attr >= d.AttrCount) return "—";
		int off = d.AttrValueOffset[attr];
		int end = d.AttrValueOffset[attr + 1];
		int idx = off + value - 1;
		return idx < end ? d.AttrValueName[idx] : "—";
	}

	/// <summary>按名字找属性下标（找不到 -1）。</summary>
	public static int IndexOf(string name)
	{
		XyAttrData d = Data;
		for (int i = 0; i < d.AttrCount; i++)
		{
			if (string.Equals(d.AttrName[i], name, StringComparison.Ordinal)) return i;
		}
		return -1;
	}

	// ---------- 自定参数（108 条，固定，不分年） ----------

	public static int ParamCount => Data.ParamCount;

	public static string ParamName(int param) => Data.ParamName[param];

	public static int ParamMo(int param) => Data.ParamMo[param];

	/// <summary>参数在某位置的取值：pos 0..5 = 一~六，6 = 特。</summary>
	public static int ParamValue(int param, int pos, int ball)
	{
		XyAttrData d = Data;
		if (param < 0 || param >= d.ParamCount) return 0;
		if (ball < 0 || ball >= d.SegLen) return 0;
		return d.ParamSegments[param * d.SegLen + ball];
	}

	/// <summary>参数某位置的显示名（如下标 0 的「一半头」）。</summary>
	public static string ParamPosName(int param, int pos)
	{
		XyAttrData d = Data;
		if (param < 0 || param >= d.ParamCount) return "";
		return d.ParamPosName[param * 7 + pos];
	}

	/// <summary>
	/// 扩展池条目（AllNames 下标，形如 属性×7 + 位置）的模数。
	/// 368 属性各用自己的 mo；108 参数同理。原版「属性决定结果模数」。
	/// </summary>
	public static int ModOfItem(int id)
	{
		XyAttrData d = Data;
		if (id < 0) return 49;
		int a = id / 7;
		if (a < d.AttrCount) return d.AttrMo[a];
		int q = a - d.AttrCount;
		if (q < d.ParamCount) return d.ParamMo[q];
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
			XyAttrData d = Data;
			string[] arr = new string[(d.AttrCount + d.ParamCount) * 7];
			int k = 0;
			for (int a = 0; a < d.AttrCount; a++)
			{
				for (int p = 0; p < 7; p++) arr[k++] = d.AttrName[a] + "-" + CnPos[p];
			}
			for (int q = 0; q < d.ParamCount; q++)
			{
				for (int p = 0; p < 7; p++) arr[k++] = d.ParamName[q] + "-" + CnPos[p];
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
		XyAttrData d = Data;
		int[] flat = new int[6];
		Array.Copy(balls, flat, 6);
		if (sizeOrder) Array.Sort(flat);

		int[] arr = new int[AllNames.Length];
		int k = 0;
		for (int a = 0; a < d.AttrCount; a++)
		{
			for (int p = 0; p < 7; p++)
			{
				int ball = p < 6 ? flat[p] : balls[6];
				arr[k++] = Value(a, ball, year);
			}
		}
		for (int q = 0; q < d.ParamCount; q++)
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
