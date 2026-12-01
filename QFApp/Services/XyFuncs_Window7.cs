using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QFApp.Services;

// ============================================================================
// 窗口7「方案设计」5 个功能 —— 逐行照 Dth742 源码翻译
//
//   .fan 读写        CFanganXy::LoadFile / SaveFile          FanganXy.cpp 567 / 503
//                    CFanganXy::LoadTermItem / LoadLChild / LoadRChild  153 / 175 / 1044
//   方案计算         MakeFanganComputer                       BaseData.cpp 40333
//                    CFanganXy::FanganComputer / ComputeStep  FanganXy.cpp 1162 / 2625
//                    JudgeXyChumaPosNew                      BaseData.cpp 37646
//   自动方案计算     MakeXy7AutoFanganComputer                 BaseData.cpp 53777
//   目录连算         MuluFanganLianshuan                       BaseData.cpp 60931
//                    TiquModeSelectLianshuan                   BaseData.cpp 40923
//   方案结果提取     MakeFanganJieguoTiqu                      BaseData.cpp 48393
//                    TiquTiaojianData                          BaseData.cpp 41679
//                    HuodeFaJieguoQianqiData                   BaseData.cpp 44607
//                    GetTextResultData                         BaseData.cpp 42527
//   送数据中心       MakeFanganJieguoToDataCenter              BaseData.cpp 48639
//   统计显示         ShowXyTongjiShuju / KaichuShuxingBenqi    37570 / 43456
//
// 步骤执行覆盖（其余指令类本版还没有对应的窗口引擎，执行时按 ComputeStep 的语义
// 让该步骤失败并在输出里给出「缺口：步骤 N 是 <类>.<动作>」的确定结论，不伪造结果）：
//   已实现：公式验证类（步骤自带公式文本时）、基本操作类 21~26、
//           方案后期处理类（结果提取 1~13 / 直送数据中心 14）
//   缺口  ：目录循环类、公式查询类、批量计算类、号码统计类、结果综合类、
//           分组功能类、随机公式类、方案后期处理类的组合提取/同位提取
// ============================================================================

/// <summary>XIAZHU：long55 m_nfield。字段含义照源码用法：</summary>
internal sealed class XyZhu
{
	public const int FieldDir = 53;    // 计算方向
	public const int FieldPos = 52;    // 期次位置
	public const int FieldType = 54;   // 公式类
	public const int FieldValid = 50;  // 有效标志
	public const int FieldClass = 3;   // 公式类（窗口设置里）
	public const int FieldItems = 6;   // 公式项数
	public const int FieldLian = 42;   // 连对数
	public const int FieldLeft = 53;   // 左界
	public const int FieldRight = 33;  // 右界

	public long[] F = new long[55];

	public XyZhu() { F[FieldType] = -1; }

	public XyZhu Clone()
	{
		XyZhu z = new XyZhu();
		Array.Copy(F, z.F, 55);
		return z;
	}
}

/// <summary>
/// STEPOFFANGAN 的一个结点。磁盘记录长度按实测 = 100 字节
/// （328 个 .fan 样本里 anHead[5]-anHead[11]-4 全是 100 的整数倍）：
/// 0..15 四个指针（只用「是否非 0」，决定子树在文件里存不存在）；
/// 16 m_bValidStep / 17 m_bWindow / 18 m_iWorkType / 20 m_nWorkHelp1 / 24 m_nWorkHelp2 /
/// 28 m_bResultMake / 32 m_nResultSaveTo / 36 m_bHasXiangxiCanshu /
/// 37 取多的标志、40 其位数 / 44 取少的标志、48 其位数 / 52 取第的标志、56 起始、60 结束 /
/// 64 舍多的标志、68 其位数 / 72 舍少的标志、76 其位数 / 80 舍第的标志、84 起始、88 结束 /
/// 92 m_iPosXySetValue / 94 m_iPosPathfile / 96 m_iPosCanshu / 98 m_iDataSpace。
///
/// 实测说明：样本里「取最高位 + 位数 5」的步骤，位数=5 而 37 号标志字节=0，
/// 说明这一版用「位数 &gt; 0」表示该筛选项启用，所以两者取「或」。
/// </summary>
internal sealed class XyFanStep
{
	public const int Size = 100;

	public int Index;
	public bool HasLChild;
	public bool HasRChild;

	public int ValidStep;     // 0 静态无效, 1 动态无效, 2 有效
	public int Window;        // m_bWindow：0..6、7 基本操作、8 随机、9 方案后期
	public int WorkType;      // m_iWorkType
	public int WorkHelp1;
	public int WorkHelp2;
	public int ResultMake;    // 1..13 提取方式，14 直送数据中心
	public int ResultSaveTo;  // 0 交父步骤，1..11 暂存器
	public int HasXiangxi;

	public int QuZhuiduo;
	public int QuZhuiduoWeishu;
	public int QuZhuishao;
	public int QuZhuishaoWeishu;
	public int QuZhongjian;
	public int QuZhongjianStart;
	public int QuZhongjianEnd;
	public int SheZhuiduo;
	public int SheZhuiduoWeishu;
	public int SheZhuishao;
	public int SheZhuishaoWeishu;
	public int SheZhongjian;
	public int SheZhongjianStart;
	public int SheZhongjianEnd;

	public int PosXySetValue;
	public int PosPathfile;
	public int PosCanshu;
	public int DataSpace;

	public XyFanStep LChild;
	public XyFanStep RChild;

	public string ClassName
	{
		get
		{
			string s;
			return FanNames.ClassNames.TryGetValue(Window, out s) ? s : ("类" + Window);
		}
	}

	public string ActionName
	{
		get
		{
			string s;
			if (Window == 7 && FanNames.BasicOps.TryGetValue(WorkType, out s)) return s;
			if (FanNames.Actions.TryGetValue(Window * 1000 + WorkType, out s)) return s;
			return "#" + WorkType.ToString("X2");
		}
	}

	public string Text(int number)
	{
		List<string> ps = new List<string>();
		if (WorkHelp1 != 0) ps.Add(WorkHelp1.ToString());
		if (WorkHelp2 != 0) ps.Add(WorkHelp2.ToString());
		string param = ps.Count == 0 ? "" : "    辅助[" + string.Join(", ", ps) + "]";
		StringBuilder sb = new StringBuilder();
		sb.Append(number).Append(". ").Append(ClassName).Append('.').Append(ActionName).Append(param);
		if (ResultMake > 0) sb.Append("    提取方式:").Append(XyFanNames.ResultMakeName(ResultMake));
		if (ResultSaveTo > 0) sb.Append("    存暂存器:").Append(ResultSaveTo);
		if (PosXySetValue > 0) sb.Append("    设置值#").Append(PosXySetValue);
		return sb.ToString();
	}
}

/// <summary>提取方式名称（m_bResultMake 1..14）。</summary>
internal static class XyFanNames
{
	public static string ResultMakeName(int mode)
	{
		switch (mode)
		{
			case 1: return "取结果综合";
			case 2: return "取百分比综合";
			case 3: return "取最低位";
			case 4: return "取最高位";
			case 5: return "取两头";
			case 6: return "取非最低位";
			case 7: return "取非最高位";
			case 8: return "取非两头";
			case 9: return "取定位";
			case 10: return "取绝对同位";
			case 11: return "取最低位(只一项)";
			case 12: return "取最高位(只一项)";
			case 13: return "取次数";
			case 14: return "直送数据中心";
			default: return "不提取";
		}
	}
}

/// <summary>
/// .fan 方案文件的字节级读写：CFanganXy::LoadFile(567) / SaveFile(503)。
/// 头部 20 个 long：
///   [0]=1313228628（'T','G','F','N'）[1]=80
///   [4]/[5] 目录名字串数量/起始地址（每条 MAX_PATH=260 字节）
///   [6]/[7] 查询参数表数量/起始地址（每条 STRU1024BYTE=1024 字节）
///   [8]/[9] 窗口设置值数量/起始地址（每条 XIAZHU=55*4=220 字节）
///   [11] 条件组合（步骤树）起始地址 = 80
/// </summary>
internal sealed class XyFanScheme
{
	public const int HeaderSize = 80;
	public const int StrSize = 260;
	public const int ParamSize = 1024;
	public const int ZhuSize = 220;
	public const int Magic = 1313228628;

	public readonly List<XyFanStep> Flat = new List<XyFanStep>();
	public readonly List<string> Strings = new List<string>();
	public readonly List<byte[]> Params = new List<byte[]>();
	public readonly List<XyZhu> SetValues = new List<XyZhu>();
	public XyFanStep Root;
	public byte[] Data;
	public string Path = "";
	public string Error = "";

	public int StepCount { get { return Flat.Count; } }

	public static XyFanScheme Load(string path)
	{
		XyFanScheme f = new XyFanScheme();
		f.Path = path;
		try
		{
			f.ReadBytes(File.ReadAllBytes(path));
		}
		catch (Exception ex)
		{
			f.Error = ex.GetType().Name + " " + ex.Message;
			f.Root = null;
		}
		return f;
	}

	public static XyFanScheme LoadBytes(byte[] data)
	{
		XyFanScheme f = new XyFanScheme();
		f.ReadBytes(data);
		return f;
	}

	private void ReadBytes(byte[] data)
	{
		Error = "";
		if (data == null || data.Length < HeaderSize + XyFanStep.Size)
		{
			Error = "文件太小，不是 .fan 方案文件";
			return;
		}
		if (BitConverter.ToInt32(data, 0) != Magic || BitConverter.ToInt32(data, 4) != 80)
		{
			Error = "文件头不是 TGFN/80，不是 .fan 方案文件";
			return;
		}
		int stepOff = BitConverter.ToInt32(data, 44);       // anHead[11]
		if (stepOff < HeaderSize || stepOff >= data.Length)
		{
			Error = "步骤区偏移无效：" + stepOff;
			return;
		}
		Data = (byte[])data.Clone();

		int off = stepOff;
		int guard = 0;
		Root = ReadNode(data, ref off, 0, ref guard);
		if (Root == null)
		{
			Error = "步骤树读取失败";
			return;
		}

		int strCount = BitConverter.ToInt32(data, 16);      // anHead[4]
		int strOff = BitConverter.ToInt32(data, 20);        // anHead[5]
		if (strCount > 0 && strOff > 0 && strOff < data.Length)
		{
			for (int i = 0; i < strCount; i++)
			{
				int p = strOff + i * StrSize;
				if (p + StrSize > data.Length) break;
				Strings.Add(ReadCString(data, p, StrSize));
			}
		}

		int parCount = BitConverter.ToInt32(data, 24);      // anHead[6]
		int parOff = BitConverter.ToInt32(data, 28);        // anHead[7]
		if (parCount > 0 && parOff > 0 && parOff < data.Length)
		{
			for (int i = 0; i < parCount; i++)
			{
				int p = parOff + i * ParamSize;
				if (p + ParamSize > data.Length) break;
				byte[] buf = new byte[ParamSize];
				Array.Copy(data, p, buf, 0, ParamSize);
				Params.Add(buf);
			}
		}

		int setCount = BitConverter.ToInt32(data, 32);      // anHead[8]
		int setOff = BitConverter.ToInt32(data, 36);        // anHead[9]
		if (setCount > 0 && setOff > 0 && setOff < data.Length)
		{
			for (int i = 0; i < setCount; i++)
			{
				int p = setOff + i * ZhuSize;
				if (p + ZhuSize > data.Length) break;
				XyZhu z = new XyZhu();
				for (int k = 0; k < 55; k++) z.F[k] = BitConverter.ToInt32(data, p + k * 4);
				SetValues.Add(z);
			}
		}
	}

	private XyFanStep ReadNode(byte[] data, ref int off, int depth, ref int guard)
	{
		if (depth > 40 || guard > 2000) return null;
		if (off + XyFanStep.Size > data.Length) return null;
		XyFanStep s = new XyFanStep();
		s.Index = Flat.Count;
		s.HasLChild = BitConverter.ToInt32(data, off + 8) != 0;
		s.HasRChild = BitConverter.ToInt32(data, off + 12) != 0;
		s.ValidStep = data[off + 16];
		s.Window = data[off + 17];
		s.WorkType = BitConverter.ToUInt16(data, off + 18);
		s.WorkHelp1 = BitConverter.ToInt32(data, off + 20);
		s.WorkHelp2 = BitConverter.ToInt32(data, off + 24);
		s.ResultMake = data[off + 28];
		s.ResultSaveTo = BitConverter.ToInt32(data, off + 32);
		s.HasXiangxi = data[off + 36];

		s.QuZhuiduoWeishu = BitConverter.ToInt32(data, off + 40);
		s.QuZhuishaoWeishu = BitConverter.ToInt32(data, off + 48);
		s.QuZhongjianStart = BitConverter.ToInt32(data, off + 56);
		s.QuZhongjianEnd = BitConverter.ToInt32(data, off + 60);
		s.SheZhuiduoWeishu = BitConverter.ToInt32(data, off + 68);
		s.SheZhuishaoWeishu = BitConverter.ToInt32(data, off + 76);
		s.SheZhongjianStart = BitConverter.ToInt32(data, off + 84);
		s.SheZhongjianEnd = BitConverter.ToInt32(data, off + 88);

		// 标志字节为 0 但位数 > 0 的样本大量存在（见类注释），取「或」
		s.QuZhuiduo = (data[off + 37] != 0 || s.QuZhuiduoWeishu > 0) ? 1 : 0;
		s.QuZhuishao = (data[off + 44] != 0 || s.QuZhuishaoWeishu > 0) ? 1 : 0;
		s.QuZhongjian = data[off + 52] != 0 ? 1 : 0;
		s.SheZhuiduo = data[off + 64] != 0 ? 1 : 0;
		s.SheZhuishao = data[off + 72] != 0 ? 1 : 0;
		s.SheZhongjian = data[off + 80] != 0 ? 1 : 0;

		s.PosXySetValue = BitConverter.ToUInt16(data, off + 92);
		s.PosPathfile = BitConverter.ToUInt16(data, off + 94);
		s.PosCanshu = BitConverter.ToUInt16(data, off + 96);
		s.DataSpace = BitConverter.ToUInt16(data, off + 98);

		Flat.Add(s);
		off += XyFanStep.Size;
		guard++;

		// 源码 SaveTermItem：本结点 → 左子树 → 右子树；LoadLChild 同样顺序递归
		if (s.HasLChild) s.LChild = ReadNode(data, ref off, depth + 1, ref guard);
		if (s.HasRChild) s.RChild = ReadNode(data, ref off, depth + 1, ref guard);
		return s;
	}

	private static string ReadCString(byte[] data, int off, int size)
	{
		int n = 0;
		while (n < size && data[off + n] != 0) n++;
		if (n == 0) return "";
		try
		{
			// 原版是 GBK 单字节串；纯 ASCII 部分按 UTF8 读也不会错，非 ASCII 走 GBK
			byte[] raw = new byte[n];
			Array.Copy(data, off, raw, 0, n);
			return System.Text.Encoding.GetEncoding(936).GetString(raw);
		}
		catch (Exception)
		{
			StringBuilder sb = new StringBuilder(n);
			for (int i = 0; i < n; i++) sb.Append((char)data[off + i]);
			return sb.ToString();
		}
	}

	/// <summary>把某个窗口设置值写进内存副本（自动方案计算用），只改 55 个 long 里指定的字段。</summary>
	public void PatchSetValue(int index, int field, int value)
	{
		if (Data == null) return;
		int setOff = BitConverter.ToInt32(Data, 36);
		if (setOff <= 0 || index < 0 || index >= SetValues.Count) return;
		int p = setOff + index * ZhuSize + field * 4;
		if (p + 4 > Data.Length) return;
		byte[] b = BitConverter.GetBytes(value);
		Array.Copy(b, 0, Data, p, 4);
		if (index < SetValues.Count) SetValues[index].F[field] = value;
	}

	/// <summary>步骤树文本（1 层缩进表示子步骤）。</summary>
	public string StepText()
	{
		StringBuilder sb = new StringBuilder();
		int n = 0;
		Walk(Root, 0, ref n, sb);
		return sb.ToString();
	}

	private static void Walk(XyFanStep s, int depth, ref int n, StringBuilder sb)
	{
		if (s == null || depth > 20) return;
		n++;
		sb.Append(new string(' ', depth * 2)).Append(s.Text(n)).Append('\n');
		Walk(s.LChild, depth + 1, ref n, sb);
		Walk(s.RChild, depth, ref n, sb);
	}
}

/// <summary>
/// CFanganXy::FanganComputer(1162) / ComputeStep(2625) 的翻译。
/// 一期的执行 = 从根步骤开始按「本步骤 → 左子树 → 右子树」递归；
/// 每个步骤把结果写进自己的数据空间（m_iDataSpace），再由 JieguoShangcun 上交。
/// </summary>
internal sealed class XyFanRun
{
	public List<XyVerify.Row> Rows;
	public int EndIndex;
	public int Dir = 6;
	public bool SizeOrder = true;
	public int Terms = 10;

	/// <summary>步骤数据空间（下标 = m_iDataSpace）。</summary>
	public readonly List<XyZhu> Space = new List<XyZhu>();

	/// <summary>本期的执行缺口（步骤不可执行的原因）。</summary>
	public readonly List<string> Gaps = new List<string>();

	public XyFanScheme Scheme;

	public XyZhu Run(int pos, int dir)
	{
		if (Scheme == null || Scheme.Root == null) return new XyZhu();
		EnsureSpace(Scheme.Root, 0);
		for (int i = 0; i < Space.Count; i++) Space[i] = new XyZhu();

		XyZhu baseZhu = Space[0];
		baseZhu.F[XyZhu.FieldType] = -1;
		baseZhu.F[XyZhu.FieldDir] = dir;
		baseZhu.F[XyZhu.FieldPos] = pos;

		bool ok = ComputeStep(Scheme.Root, null, pos, dir, baseZhu);
		XyZhu top = Space[0];
		if (ok) return top;
		return null;
	}

	private void EnsureSpace(XyFanStep s, int depth)
	{
		if (s == null || depth > 40) return;
		int need = s.DataSpace + 1;
		while (Space.Count < need) Space.Add(new XyZhu());
		EnsureSpace(s.LChild, depth + 1);
		EnsureSpace(s.RChild, depth + 1);
	}

	/// <summary>ComputeStep：本步骤 → 结果上存 → 兄弟步骤。</summary>
	private bool ComputeStep(XyFanStep step, XyFanStep parentTrue, int pos, int dir, XyZhu parentResult)
	{
		if (step == null) return false;
		if (step.Window < 0 || step.Window > 9) return false;

		XyZhu child = new XyZhu();
		child.F[XyZhu.FieldDir] = dir;
		child.F[XyZhu.FieldPos] = pos;
		bool ok = Dispatch(step, pos, dir, child);
		if (ok && child.F[XyZhu.FieldType] >= 0 && step.DataSpace >= 0 && step.DataSpace < Space.Count)
		{
			child.F[XyZhu.FieldDir] = dir;
			child.F[XyZhu.FieldPos] = pos;
			Space[step.DataSpace] = child;
		}

		// 本条件的结果上存（源码：m_bWindow != 9 || m_iWorkType != 13 时才上存）
		if (ok && step.ResultMake > 0 && !(step.Window == 9 && step.WorkType == 13))
			Upload(step, parentTrue, child, parentResult);

		// 计算兄弟条件
		if (ok && step.RChild != null)
		{
			if (!ComputeStep(step.RChild, parentTrue, pos, dir, parentResult)) ok = false;
		}
		return ok;
	}

	/// <summary>
	/// JieguoShangcun(2698)：m_nResultSaveTo==0 → 上交父步骤（次数合并）；1..11 → 存进暂存器。
	/// 本版没有暂存器界面（原版 SaveTextDataToTempsave 显示到窗口7 的暂存区），
	/// 所以 1..11 的保存按「存进 Space[ResultSaveTo] 并标记待显示」处理。
	/// </summary>
	private void Upload(XyFanStep step, XyFanStep parentTrue, XyZhu child, XyZhu parentResult)
	{
		int saveTo = step.ResultSaveTo;
		if (saveTo == 0)
		{
			MergeCounts(parentResult, child);
			return;
		}
		if (saveTo >= 1 && saveTo <= 11)
		{
			while (Space.Count <= saveTo) Space.Add(new XyZhu());
			XyZhu t = Space[saveTo];
			MergeCounts(t, child);
			Space[saveTo] = t;
		}
	}

	/// <summary>BuzouTiquDataShangchuan 的次数合并：同名类时按项累加，否则覆盖。</summary>
	private static void MergeCounts(XyZhu dst, XyZhu src)
	{
		if (dst == null || src == null) return;
		if (src.F[XyZhu.FieldType] < 0) return;
		if (dst.F[XyZhu.FieldType] < 0)
		{
			int type = (int)src.F[XyZhu.FieldType];
			int mod = XyClassTables.Mods[type];
			for (int i = 1; i <= mod && i < 55; i++) dst.F[i] += src.F[i];
			dst.F[XyZhu.FieldType] = src.F[XyZhu.FieldType];
		}
		else if (dst.F[XyZhu.FieldType] == src.F[XyZhu.FieldType])
		{
			int mod = XyClassTables.Mods[(int)src.F[XyZhu.FieldType]];
			for (int i = 1; i <= mod && i < 55; i++) dst.F[i] += src.F[i];
		}
		else
		{
			Array.Copy(src.F, dst.F, 55);
		}
	}

	private bool Dispatch(XyFanStep step, int pos, int dir, XyZhu result)
	{
		switch (step.Window)
		{
			case 2:
				return RunVerifyStep(step, pos, dir, result);
			case 7:
				return RunBasicStep(step, pos, dir, result);
			case 9:
				return RunPostStep(step, pos, dir, result);
			default:
				Gaps.Add("步骤 " + (step.Index + 1) + " " + step.ClassName + "." + step.ActionName
					+ "：本版没有该窗口引擎");
				return false;
		}
	}

	/// <summary>
	/// 公式验证类步骤：步骤里若带公式文本（参数表 / 目录名表里能解析出公式），
	/// 就按窗口2 的验证逻辑跑一遍，把「该期结果值」的次数数组交给下一步。
	/// 步骤不带公式文本时（正常方案的公式来自上一步查询结果），这一步无法执行。
	/// </summary>
	private bool RunVerifyStep(XyFanStep step, int pos, int dir, XyZhu result)
	{
		string text = StepText(step);
		int bad;
		List<FormulaParser.Formula> list = FormulaParser.Parse(text, out bad);
		if (list.Count == 0)
		{
			Gaps.Add("步骤 " + (step.Index + 1) + " " + step.ClassName + "." + step.ActionName
				+ "：步骤里没有可解析的公式文本（公式应来自上一步查询结果）");
			return false;
		}
		if (Rows == null || Rows.Count == 0 || pos < 1 || pos >= Rows.Count)
		{
			Gaps.Add("步骤 " + (step.Index + 1) + "：期次位置 " + pos + " 无开奖数据");
			return false;
		}
		int terms = Terms > 0 ? Terms : 10;
		int count = 0;
		foreach (FormulaParser.Formula f in list)
		{
			XyW2Stats st = XyW2Engine.Run(f, Rows, Math.Min(pos, Rows.Count - 1), terms, dir,
				XyVerify.Mode.Xiaoyao, 0, 0, false);
			if (!st.Valid) continue;
			count++;
		}
		if (count == 0)
		{
			Gaps.Add("步骤 " + (step.Index + 1) + "：公式期次不足，验证不出结果");
			return false;
		}
		result.F[XyZhu.FieldType] = XyClassValue.IndexOf(list[0].Tag);
		result.F[XyZhu.FieldDir] = dir;
		result.F[XyZhu.FieldPos] = pos;
		return true;
	}

	/// <summary>基本操作类 21~26（ChuliFanganWindow7 2548），其余工作类型在 In0，本版未移植。</summary>
	private bool RunBasicStep(XyFanStep step, int pos, int dir, XyZhu result)
	{
		switch (step.WorkType)
		{
			case 21:   // 修改当前循环的计算方向(1..9)
			case 22:   // 增减当前循环的期次位置
			case 23:   // 当前循环数字 → 名称
			case 24:   // 名称 → 目录
			case 25:   // 设置当前循环默认目录
			case 26:   // 设置当前循环默认名称
				result.F[XyZhu.FieldDir] = dir;
				result.F[XyZhu.FieldPos] = pos;
				return true;
			default:
				Gaps.Add("步骤 " + (step.Index + 1) + " " + step.ClassName + "." + step.ActionName
					+ "：基本操作类的循环/汇总在 HandleFangangTiaojianIn0，本版未移植");
				return false;
		}
	}

	/// <summary>方案后期处理类（HandleFangangTiaojianIn9）：结果提取 1..13、直送数据中心 14。</summary>
	private bool RunPostStep(XyFanStep step, int pos, int dir, XyZhu result)
	{
		if (step.ResultMake >= 1 && step.ResultMake <= 13)
		{
			XyZhu src = PickSource(step);
			if (src == null || src.F[XyZhu.FieldType] < 0)
			{
				Gaps.Add("步骤 " + (step.Index + 1) + "：上前一步没有可提取的数据");
				return false;
			}
			src.F[XyZhu.FieldPos] = pos;
			src.F[XyZhu.FieldDir] = dir;
			XyZhu outZhu = XyFanTiqu.Tiqu(src, step);
			if (outZhu == null || outZhu.F[XyZhu.FieldType] < 0)
			{
				Gaps.Add("步骤 " + (step.Index + 1) + "：提取结果为空（" + XyFanNames.ResultMakeName(step.ResultMake) + "）");
				return false;
			}
			Array.Copy(outZhu.F, result.F, 55);
			return true;
		}
		if (step.ResultMake == 14)
		{
			XyZhu src = PickSource(step);
			if (src == null || src.F[XyZhu.FieldType] < 0)
			{
				Gaps.Add("步骤 " + (step.Index + 1) + "：直送数据中心时没有数据");
				return false;
			}
			Array.Copy(src.F, result.F, 55);
			return true;
		}
		Gaps.Add("步骤 " + (step.Index + 1) + "：提取方式为「不提取」，无结果");
		return false;
	}

	private XyZhu PickSource(XyFanStep step)
	{
		if (step.LChild != null && step.LChild.DataSpace >= 0 && step.LChild.DataSpace < Space.Count)
		{
			XyZhu z = Space[step.LChild.DataSpace];
			if (z != null && z.F[XyZhu.FieldType] >= 0) return z.Clone();
		}
		for (int i = Space.Count - 1; i >= 0; i--)
		{
			if (Space[i] != null && Space[i].F[XyZhu.FieldType] >= 0) return Space[i].Clone();
		}
		return null;
	}

	/// <summary>步骤的附加文本：先看目录名表（m_iPosPathfile），再看查询参数表（m_iPosCanshu）。</summary>
	private string StepText(XyFanStep step)
	{
		StringBuilder sb = new StringBuilder();
		if (Scheme == null) return "";
		if (step.PosPathfile > 0 && step.PosPathfile < Scheme.Strings.Count)
			sb.Append(Scheme.Strings[step.PosPathfile]).Append('\n');
		if (step.PosCanshu > 0 && step.PosCanshu < Scheme.Params.Count)
			sb.Append(BytesToText(Scheme.Params[step.PosCanshu]));
		return sb.ToString();
	}

	private static string BytesToText(byte[] b)
	{
		if (b == null) return "";
		int n = 0;
		while (n < b.Length && b[n] != 0) n++;
		if (n == 0) return "";
		byte[] raw = new byte[n];
		Array.Copy(b, raw, n);
		try
		{
			return System.Text.Encoding.GetEncoding(936).GetString(raw);
		}
		catch (Exception)
		{
			StringBuilder sb = new StringBuilder(n);
			for (int i = 0; i < n; i++) sb.Append((char)b[i]);
			return sb.ToString();
		}
	}
}

/// <summary>
/// TiquTiaojianData(41679) 的逐分支翻译 —— 提取方式 1..13。
/// ShowXyTongjiShuju(37570) / KaichuShuxingBenqi(43456) / JudgeXyChumaPosNew(37646) 也在这里。
/// </summary>
internal static class XyFanTiqu
{
	/// <summary>提取本条件指定的数据；失败返回 null。</summary>
	public static XyZhu Tiqu(XyZhu src, XyFanStep step)
	{
		if (src == null || step == null) return null;
		int mode = step.ResultMake;
		int type = (int)src.F[XyZhu.FieldType];
		int dir = (int)src.F[XyZhu.FieldDir];
		int pos = (int)src.F[XyZhu.FieldPos];
		if (mode < 1 || mode > 13 || type < 0 || type >= XyClassTables.Count) return null;
		if (dir < 0 || dir > 8) return null;

		int mog = XyClassTables.Mods[type];
		long[] a = src.F;
		XyZhu dst = new XyZhu();
		dst.F[XyZhu.FieldType] = type;
		dst.F[XyZhu.FieldDir] = dir;
		dst.F[XyZhu.FieldPos] = pos;

		long maxTimes = a[1], minTimes = a[1];
		for (int c = 2; c <= mog; c++)
		{
			if (maxTimes < a[c]) maxTimes = a[c];
			else if (minTimes > a[c]) minTimes = a[c];
		}
		bool hasDiff = maxTimes > minTimes && minTimes >= 0;

		switch (mode)
		{
			case 1:      // 取结果综合
				return src.Clone();

			case 2:      // 取百分比综合
			{
				long total = 0;
				for (int c = 1; c <= mog; c++) total += a[c];
				if (total > 0)
					for (int c = 1; c <= mog; c++) dst.F[c] = a[c] * 10000 / total;
				return dst;
			}

			case 3:      // 取最低位
			{
				if (!hasDiff) return dst;
				if (step.QuZhuishao != 0)
				{
					if (minTimes < step.QuZhuishaoWeishu)
						for (int c = 1; c <= mog; c++) if (a[c] == minTimes) dst.F[c] = 1;
				}
				else
				{
					for (int c = 1; c <= mog; c++) if (a[c] == minTimes) dst.F[c] = 1;
				}
				return dst;
			}

			case 4:      // 取最高位
			{
				if (!hasDiff) return dst;
				if (step.QuZhuiduo != 0)
				{
					if (maxTimes > step.QuZhuiduoWeishu)
						for (int c = 1; c <= mog; c++) if (a[c] == maxTimes) dst.F[c] = 1;
				}
				else
				{
					for (int c = 1; c <= mog; c++) if (a[c] == maxTimes) dst.F[c] = 1;
				}
				return dst;
			}

			case 5:      // 取两头
			{
				if (!hasDiff) return dst;
				for (int c = 1; c <= mog; c++) if (a[c] == maxTimes || a[c] == minTimes) dst.F[c] = 1;
				return dst;
			}

			case 6:      // 取非最低位
			{
				if (!hasDiff) return dst;
				for (int c = 1; c <= mog; c++) if (a[c] != minTimes) dst.F[c] = 1;
				return dst;
			}

			case 7:      // 取非最高位
			{
				if (!hasDiff) return dst;
				for (int c = 1; c <= mog; c++) if (a[c] != maxTimes) dst.F[c] = 1;
				return dst;
			}

			case 8:      // 取非两头
			{
				if (!hasDiff) return dst;
				for (int c = 1; c <= mog; c++) if (a[c] != maxTimes && a[c] != minTimes) dst.F[c] = 1;
				return dst;
			}

			case 9:      // 取定位
			case 10:     // 取绝对同位
			{
				if (!hasDiff) return dst;
				long[] anData = new long[55];
				long add = 0;
				for (long line = minTimes; line <= maxTimes; line++)
				{
					if (mode == 9)
					{
						long noFind = 1;
						for (int c = 1; c <= mog; c++)
						{
							if (a[c] == line)
							{
								if (noFind != 0) { noFind = 0; add++; }
								anData[c] = add;
							}
						}
					}
					else
					{
						for (int c = 1; c <= mog; c++)
						{
							if (a[c] == line) { add++; anData[c] = add; }
						}
					}
				}
				if (step.QuZhongjian != 0 || step.QuZhuiduo != 0 || step.QuZhuishao != 0)
				{
					if (step.QuZhuiduo != 0)
					{
						long v = add - step.QuZhuiduoWeishu;
						for (int c = 1; c <= mog; c++) if (anData[c] > v) dst.F[c] = 1;
					}
					if (step.QuZhuishao != 0)
					{
						long v = step.QuZhuishaoWeishu;
						for (int c = 1; c <= mog; c++) if (anData[c] <= v) dst.F[c] = 1;
					}
					if (step.QuZhongjian != 0)
					{
						long v1 = step.QuZhongjianStart;
						long v2 = step.QuZhongjianEnd;
						for (int c = 1; c <= mog; c++) if (anData[c] >= v1 && anData[c] <= v2) dst.F[c] = 1;
					}
				}
				else
				{
					for (int c = 1; c <= mog; c++) dst.F[c] = 1;
				}
				if (step.SheZhuiduo != 0)
				{
					long v = add - step.SheZhuiduoWeishu;
					for (int c = 1; c <= mog; c++) if (anData[c] > v) dst.F[c] = 0;
				}
				if (step.SheZhuishao != 0)
				{
					long v = step.SheZhuishaoWeishu;
					for (int c = 1; c <= mog; c++) if (anData[c] <= v) dst.F[c] = 0;
				}
				if (step.SheZhongjian != 0)
				{
					long v1 = step.SheZhongjianStart;
					long v2 = step.SheZhongjianEnd;
					for (int c = 1; c <= mog; c++) if (anData[c] >= v1 && anData[c] <= v2) dst.F[c] = 0;
				}
				return dst;
			}

			case 11:     // 取最低位(只一项)
			{
				if (!hasDiff) return dst;
				List<int> hits = new List<int>();
				for (int c = 1; c <= mog; c++) if (a[c] == minTimes) hits.Add(c);
				if (hits.Count != 1) return dst;
				int c0 = hits[0];
				if (step.QuZhuishao != 0 && a[c0] >= step.QuZhuishaoWeishu) return dst;
				dst.F[c0] = 1;
				return dst;
			}

			case 12:     // 取最高位(只一项)
			{
				if (!hasDiff) return dst;
				List<int> hits = new List<int>();
				for (int c = 1; c <= mog; c++) if (a[c] == maxTimes) hits.Add(c);
				if (hits.Count != 1) return dst;
				int c0 = hits[0];
				if (step.QuZhuiduo != 0 && a[c0] <= step.QuZhuiduoWeishu) return dst;
				dst.F[c0] = 1;
				return dst;
			}

			case 13:     // 取次数
			{
				if (!hasDiff) return dst;
				if (step.QuZhongjian != 0 || step.QuZhuiduo != 0 || step.QuZhuishao != 0)
				{
					if (step.QuZhuiduo != 0)
						for (int c = 1; c <= mog; c++) if (a[c] > step.QuZhuiduoWeishu) dst.F[c] = 1;
					if (step.QuZhuishao != 0)
						for (int c = 1; c <= mog; c++) if (a[c] < step.QuZhuishaoWeishu) dst.F[c] = 1;
					if (step.QuZhongjian != 0)
						for (int c = 1; c <= mog; c++)
							if (a[c] >= step.QuZhongjianStart && a[c] <= step.QuZhongjianEnd) dst.F[c] = 1;
				}
				else
				{
					for (int c = 1; c <= mog; c++) dst.F[c] = 1;
				}
				if (step.SheZhuiduo != 0)
					for (int c = 1; c <= mog; c++) if (a[c] > step.SheZhuiduoWeishu) dst.F[c] = 0;
				if (step.SheZhuishao != 0)
					for (int c = 1; c <= mog; c++) if (a[c] < step.SheZhuishaoWeishu) dst.F[c] = 0;
				if (step.SheZhongjian != 0)
					for (int c = 1; c <= mog; c++)
						if (a[c] >= step.SheZhongjianStart && a[c] <= step.SheZhongjianEnd) dst.F[c] = 0;
				return dst;
			}
		}
		return null;
	}

	/// <summary>KaichuShuxingBenqi(43456)：下期实出值在本类下出现的次数标记（1 平码，2 特码）。</summary>
	public static long[] Kaichu(List<XyVerify.Row> rows, int pos, int type, int dir)
	{
		long[] marks = new long[55];
		if (rows == null || type < 0 || type >= XyClassTables.Count) return marks;
		if (pos < 0 || pos + 1 >= rows.Count) return marks;
		int d = dir < 0 || dir > 8 ? 6 : dir;
		int low, high;
		if (d < 7) { low = high = d; }
		else if (d == 8) { low = 0; high = 6; }
		else { low = 0; high = 5; }
		int mog = XyClassTables.Mods[type];
		XyVerify.Row nxt = rows[pos + 1];
		for (int f = low; f <= high; f++)
		{
			int ball = nxt.Balls[f];
			int v = XyClassValue.Of(type, ball, nxt.Year);
			if (v > 0 && v <= mog)
			{
				if (marks[v] < 2) marks[v] = (f == 6) ? 2 : 1;
			}
		}
		return marks;
	}

	/// <summary>
	/// ShowXyTongjiShuju(37570)：把次数数组变成 〖N次〗 行。
	/// 次数分组按「先出现先列出」（源码 InsertDwordData 的插入顺序）。
	/// </summary>
	public static string ShowTongji(XyZhu z, List<XyVerify.Row> rows, int pos, bool maCi, bool percent)
	{
		if (z == null) return "";
		int type = (int)z.F[XyZhu.FieldType];
		int dir = (int)z.F[XyZhu.FieldDir];
		if (type < 0 || type >= XyClassTables.Count) return "";
		int mog = XyClassTables.Mods[type];

		long total = 0;
		List<long> order = new List<long>();
		for (int c = 1; c <= mog; c++)
		{
			long v = z.F[c];
			total += v;
			if (!order.Contains(v)) order.Add(v);
		}
		if (total < 1) total = 1;

		long[] marks = Kaichu(rows, pos, type, dir);
		StringBuilder sb = new StringBuilder();
		foreach (long times in order)
		{
			StringBuilder line = new StringBuilder();
			if (percent) line.Append("〖").Append(times).Append("次〗[")
				.Append((100.0 * times / total).ToString("0.00")).Append("%]:");
			else line.Append("〖").Append(times).Append("次〗:");
			int count = 0;
			for (int c = 1; c <= mog; c++)
			{
				if (z.F[c] != times) continue;
				if (marks[c] > 0) line.Append(marks[c] == 2 ? "★" : "☆");
				line.Append(XyW2Engine.ValueText(type, c, rows != null && pos >= 0 && pos < rows.Count ? rows[pos].Year : DateTime.Now.Year));
				line.Append(',');
				count++;
			}
			if (maCi) line.Append('(').Append(count).Append("码)");
			sb.Append(line).Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>JudgeXyChumaPosNew(37646)：本期实出值落在次数数组的哪个位置，返回 0/1。</summary>
	public static bool ChumaPos(XyZhu z, List<XyVerify.Row> rows, int pos, int dir, out long top)
	{
		top = -1;
		if (z == null || rows == null) return false;
		int type = (int)z.F[XyZhu.FieldType];
		if (type < 0 || type >= XyClassTables.Count) return false;
		if (pos < 0 || pos + 1 >= rows.Count) return false;
		int mog = XyClassTables.Mods[type];
		int d = dir < 0 || dir > 8 ? 6 : dir;
		int low, high;
		if (d < 7) { low = high = d; }
		else if (d == 8) { low = 0; high = 6; }
		else { low = 0; high = 5; }
		XyVerify.Row nxt = rows[pos + 1];
		bool any = false;
		long maxv = -1;
		for (int f = low; f <= high; f++)
		{
			int v = XyClassValue.Of(type, nxt.Balls[f], nxt.Year);
			if (v > 0 && v <= mog)
			{
				any = true;
				long times = z.F[v];
				if (times > maxv) maxv = times;
			}
		}
		if (!any) return false;
		top = maxv;
		return true;
	}
}

/// <summary>
/// 方案结果文本的解析：HuodeFaJieguoQianqiData(44607) + GetTextResultData(42527)。
/// 记录分隔行是「---------------[FALSnnnn]」（nnnn 是期次位置）；
/// 记录里的数据行形如「〖N次〗:01,02,(2码)」。
/// </summary>
internal static class XyFanResultText
{
	public sealed class Record
	{
		public int Pos;
		public XyZhu Zhu = new XyZhu();
	}

	public static List<Record> Parse(string text)
	{
		List<Record> list = new List<Record>();
		if (string.IsNullOrEmpty(text)) return list;

		List<string> cur = null;
		int curPos = 0;
		string[] lines = text.Replace("\r", "").Split('\n');
		foreach (string raw in lines)
		{
			string line = raw;
			int mark = line.IndexOf("[FALS", StringComparison.Ordinal);
			if (mark >= 0)
			{
				if (cur != null && cur.Count > 0)
				{
					Record r = new Record();
					r.Pos = curPos;
					r.Zhu = BuildZhu(cur);
					list.Add(r);
				}
				cur = new List<string>();
				curPos = 0;
				for (int i = mark + 5; i < line.Length && char.IsDigit(line[i]); i++)
					curPos = curPos * 10 + (line[i] - '0');
				continue;
			}
			if (cur == null) continue;
			int p1 = line.IndexOf('〖');
			int p2 = line.IndexOf("次〗", StringComparison.Ordinal);
			int p3 = p2 >= 0 ? line.IndexOf(':', p2) : -1;
			if (p1 >= 0 && p1 < 3 && p2 > p1 && p3 > p2) cur.Add(line);
		}
		if (cur != null && cur.Count > 0)
		{
			Record r = new Record();
			r.Pos = curPos;
			r.Zhu = BuildZhu(cur);
			list.Add(r);
		}
		return list;
	}

	/// <summary>GetTextResultData(42527)：把「〖N次〗:号码…」行累加成一期的次数数组（按号码=单特类）。</summary>
	private static XyZhu BuildZhu(List<string> dataLines)
	{
		XyZhu z = new XyZhu();
		bool any = false;
		foreach (string line in dataLines)
		{
			int p1 = line.IndexOf('〖');
			int p2 = line.IndexOf("次〗", StringComparison.Ordinal);
			int p3 = p2 >= 0 ? line.IndexOf(':', p2) : -1;
			if (p1 < 0 || p2 <= p1 || p3 <= p2) continue;
			int times;
			if (!int.TryParse(line.Substring(p1 + 1, p2 - p1 - 1).Trim(), out times) || times <= 0) continue;
			string data = line.Substring(p3 + 1);
			data = Regex.Replace(data, @"\([^)]*\)", "");
			foreach (System.Text.RegularExpressions.Match m in Regex.Matches(data, @"\d+"))
			{
				int n;
				if (!int.TryParse(m.Value, out n)) continue;
				if (n < 1 || n > 49) continue;
				z.F[n] += times;
				any = true;
			}
		}
		z.F[XyZhu.FieldType] = any ? 0 : -1;   // 只有号码时按单特类（源码：GetHaomaDataFromText 走 xiazhuTypeDA1[0]）
		return z;
	}
}

// ============================== 注册的 5 个功能 ==============================

/// <summary>方案计算 —— MakeFanganComputer 40333。</summary>
public sealed class XyFuncFanganCompute : IXyFunc
{
	public string Name { get { return "方案计算"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyFanganOps.Compute(ctx);
	}
}

/// <summary>自动方案计算 —— MakeXy7AutoFanganComputer 53777。</summary>
public sealed class XyFuncFanganAutoCompute : IXyFunc
{
	public string Name { get { return "自动方案计算"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyFanganOps.AutoCompute(ctx);
	}
}

/// <summary>目录连算 —— MuluFanganLianshuan 60931。</summary>
public sealed class XyFuncFanganDirSeries : IXyFunc
{
	public string Name { get { return "目录连算"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyFanganOps.DirSeries(ctx);
	}
}

/// <summary>方案结果提取 —— MakeFanganJieguoTiqu 48393。</summary>
public sealed class XyFuncFanganResultExtract : IXyFunc
{
	public string Name { get { return "方案结果提取"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyFanganOps.ResultExtract(ctx);
	}
}

/// <summary>送数据中心 —— MakeFanganJieguoToDataCenter 48639。</summary>
public sealed class XyFuncFanganToDataCenter : IXyFunc
{
	public string Name { get { return "送数据中心"; } }

	public string Run(XyFuncContext ctx)
	{
		return XyFanganOps.ToDataCenter(ctx);
	}
}

/// <summary>窗口7 五个功能的实现主体。</summary>
internal static class XyFanganOps
{
	/// <summary>输入里找 .fan 路径（整行或带引号都认）。</summary>
	public static string FindFanPath(string text)
	{
		if (string.IsNullOrEmpty(text)) return null;
		foreach (string raw in text.Replace("\r", "").Split('\n'))
		{
			string line = raw.Trim().Trim('"', '\'', '　', ' ');
			if (line.Length == 0) continue;
			int p = line.IndexOf(".fan", StringComparison.OrdinalIgnoreCase);
			if (p < 0) continue;
			string path = line.Substring(0, p + 4).Trim().Trim('"', '\'', ' ');
			// 「方案：C:\…\x.fan」这种前缀，从盘符或「/」起截
			int drive = path.IndexOf(":\\", StringComparison.Ordinal);
			if (drive >= 1) path = path.Substring(drive - 1);
			return path;
		}
		return null;
	}

	/// <summary>输入里找目录（存在才算）。</summary>
	public static string FindDirectory(string text)
	{
		if (string.IsNullOrEmpty(text)) return null;
		foreach (string raw in text.Replace("\r", "").Split('\n'))
		{
			string line = raw.Trim().Trim('"', '\'', '　', ' ');
			if (line.Length == 0 || line.IndexOf(".fan", StringComparison.OrdinalIgnoreCase) >= 0) continue;
			if (!line.Contains(":\\") && !line.StartsWith("/")) continue;
			try
			{
				if (Directory.Exists(line)) return line;
			}
			catch (Exception)
			{
				// 路径非法就当没有
			}
		}
		return null;
	}

	// ---------------------------------------------------------------- 方案计算

	public static string Compute(XyFuncContext ctx)
	{
		if (ctx == null) return "方案计算：上下文为空。";
		StringBuilder sb = new StringBuilder();
		int totalTerms = ctx.Terms > 0 ? ctx.Terms : 10;
		int dir = XyW2Engine.NormDir(ctx.Dir);
		List<XyVerify.Row> rows = ctx.Rows;
		int end = (rows == null || rows.Count == 0) ? 0 : Math.Min(Math.Max(0, ctx.EndIndex), rows.Count - 1);

		string path = FindFanPath(ctx.Input);
		sb.Append("方案计算（MakeFanganComputer）\n");
		if (path == null)
		{
			sb.Append("输入框第一行要给出 .fan 方案文件的完整路径。\n");
			sb.Append("例：C:\\Xy\\方案组\\002.fan\n");
			return sb.ToString();
		}
		XyFanScheme scheme = XyFanScheme.Load(path);
		sb.Append("方案文件：").Append(path).Append('\n');
		if (scheme.Root == null)
		{
			sb.Append("读取失败：").Append(scheme.Error).Append('\n');
			return sb.ToString();
		}
		sb.Append("步骤数：").Append(scheme.StepCount).Append("，窗口设置值：").Append(scheme.SetValues.Count)
		  .Append("，查询参数表：").Append(scheme.Params.Count).Append('\n');
		sb.Append("计算范围：").Append(XyW2Engine.PeriodText(rows != null && rows.Count > 0 ? rows[Math.Max(0, end - totalTerms + 1)] : null))
		  .Append(" ~ ").Append(XyW2Engine.PeriodText(rows != null && rows.Count > 0 ? rows[end] : null))
		  .Append("，共 ").Append(totalTerms).Append(" 期，").Append(XyW2Engine.DirName(dir)).Append("方向\n\n");
		sb.Append(scheme.StepText()).Append('\n');

		XyFanRun run = new XyFanRun();
		run.Rows = rows;
		run.Dir = dir;
		run.Terms = totalTerms;
		run.Scheme = scheme;

		int start = end - totalTerms + 1;
		if (start < 1) start = 1;

		// 源码：统计出特率（nCiShuTotal / nCiShuZero / nMaxFenXi / nMinFenXi）
		int ciShuTotal = 0, ciShuZero = 0;
		long maxFenXi = -1, minFenXi = -1;
		string begin = "", last = "";
		StringBuilder mid = new StringBuilder();
		StringBuilder gaps = new StringBuilder();
		int okPeriods = 0;

		for (int pos = start; pos <= end && pos < (rows == null ? 0 : rows.Count); pos++)
		{
			run.Gaps.Clear();
			XyZhu z = run.Run(pos, dir);
			string cur = XyW2Engine.PeriodText(rows[pos]);
			// 源码 FanganComputer 的文本：方案名 + 期次 + 结果
			sb.Append("方案: ").Append(Path.GetFileNameWithoutExtension(path)).Append(' ').Append(cur).Append(' ');
			if (z == null || z.F[XyZhu.FieldType] < 0)
			{
				sb.Append("计算结果出错!\n");
				for (int i = 0; i < run.Gaps.Count; i++) sb.Append("    ").Append(run.Gaps[i]).Append('\n');
				foreach (string g in run.Gaps)
					if (gaps.ToString().IndexOf(g, StringComparison.Ordinal) < 0) gaps.Append(g).Append('\n');
				sb.Append('\n');
				continue;
			}
			okPeriods++;
			int type = (int)z.F[XyZhu.FieldType];
			sb.Append(XyClassValue.NameOf(type)).Append(' ').Append(XyW2Engine.DirName((int)z.F[XyZhu.FieldDir]))
			  .Append(" 计算结果\n");
			sb.Append(XyFanTiqu.ShowTongji(z, rows, pos, true, false)).Append('\n');

			long top;
			if (XyFanTiqu.ChumaPos(z, rows, pos, dir, out top))
			{
				ciShuTotal++;
				if (top == 0) ciShuZero++;
				mid.Append(cur).Append(" - 开在( ").Append(top).Append("次 )\n");
				if (maxFenXi < 0) { maxFenXi = minFenXi = top; begin = cur; }
				else if (top < minFenXi) minFenXi = top;
				if (top > maxFenXi) maxFenXi = top;
				last = cur;
			}
		}

		sb.Append('\n');
		if (maxFenXi >= 0)
		{
			sb.Append(begin).Append(" -- ").Append(last).Append("的综合分析结果如下:\n");
			sb.Append(mid);
			sb.Append("最多出在 ").Append(maxFenXi).Append(" 次\n");
			sb.Append("最少出在 ").Append(minFenXi).Append(" 次\n");
			if (ciShuTotal > 0)
			{
				double p = 100.0 * (ciShuTotal - ciShuZero) / ciShuTotal;
				sb.Append("前 ").Append(ciShuTotal).Append("期, 共有 ").Append(ciShuZero)
				  .Append("期开出0次, 出特率为:").Append(p.ToString("0.00")).Append("%\n");
			}
		}
		sb.Append("本期范围内成功计算 ").Append(okPeriods).Append(" 期，失败 ")
		  .Append(Math.Max(0, end - start + 1 - okPeriods)).Append(" 期。\n");
		if (gaps.Length > 0)
		{
			sb.Append("\n执行缺口（本版还没有对应窗口引擎，这些步骤无法执行）：\n");
			sb.Append(gaps);
		}
		return sb.ToString();
	}

	// ------------------------------------------------------------ 自动方案计算

	public static string AutoCompute(XyFuncContext ctx)
	{
		if (ctx == null) return "自动方案计算：上下文为空。";
		StringBuilder sb = new StringBuilder();
		sb.Append("自动方案计算（MakeXy7AutoFanganComputer）\n");

		string path = FindFanPath(ctx.Input);
		if (path == null)
		{
			sb.Append("输入框第一行要给出母方案 .fan 的完整路径（原版用当前打开的方案）。\n");
			return sb.ToString();
		}
		XyFanScheme parent = XyFanScheme.Load(path);
		if (parent.Root == null)
		{
			sb.Append("母方案读取失败：").Append(parent.Error).Append('\n');
			return sb.ToString();
		}

		// 源码：在步骤里找 [公式查询类.查询窗口设置] 步骤，取它的 m_iPosXySetValue
		int setIndex = -1;
		foreach (XyFanStep s in parent.Flat)
		{
			if (s.Window == 1 && s.WorkType == 1 && s.PosXySetValue > 0
				&& s.PosXySetValue < parent.SetValues.Count)
			{
				setIndex = s.PosXySetValue;
				break;
			}
		}
		if (setIndex < 0)
		{
			sb.Append("没找到[公式查询类.查询窗口设置]步骤（源码同一判断），无法自动生成。\n");
			return sb.ToString();
		}
		sb.Append("母方案：").Append(path).Append("，设置值 #").Append(setIndex).Append('\n');

		// 属性：模 10 / 模 12 且不带干支变化（源码 m_nTotal==10||12 && m_nGanzhi<1）
		List<int> attrs = new List<int>();
		for (int i = 0; i < XyClassTables.Count; i++)
		{
			int mod = XyClassTables.Mods[i];
			if ((mod == 10 || mod == 12) && XyClassTables.Ganzhi[i] < 1) attrs.Add(i);
		}
		if (attrs.Count == 0)
		{
			sb.Append("没有可循环的属性类。\n");
			return sb.ToString();
		}

		string baseDir;
		try
		{
			baseDir = Path.Combine(Path.GetDirectoryName(path) ?? "", "自动生成");
		}
		catch (Exception ex)
		{
			sb.Append("路径无效：").Append(ex.Message).Append('\n');
			return sb.ToString();
		}

		int totalDir = 0, totalFa = 0;
		StringBuilder detail = new StringBuilder();
		try
		{
			Directory.CreateDirectory(baseDir);
			for (int k = 0; k < attrs.Count; k++)
			{
				int cls = attrs[k];
				int mod = XyClassTables.Mods[cls];
				string sub = Path.Combine(baseDir, (k + 1).ToString("000") + XyClassValue.NameOf(cls));
				Directory.CreateDirectory(sub);
				totalDir++;
				int bianhao = 1;
				for (int items = 4; items < 7; items++)
				{
					for (int lian = 3; lian < 29; lian++)
					{
						// 源码逐个设置 xiazhu 字段后再 SaveFile
						parent.PatchSetValue(setIndex, XyZhu.FieldClass, cls);
						parent.PatchSetValue(setIndex, XyZhu.FieldDir, mod == 10 ? 3 : 4);
						parent.PatchSetValue(setIndex, XyZhu.FieldRight, mod == 10 ? 3 : 4);
						parent.PatchSetValue(setIndex, XyZhu.FieldItems, items);
						parent.PatchSetValue(setIndex, XyZhu.FieldLian, lian);
						string name = Path.Combine(sub,
							bianhao.ToString("000") + items + "项" + lian + "对.fan");
						File.WriteAllBytes(name, parent.Data);
						totalFa++;
						if (totalFa <= 6) detail.Append("    ").Append(name).Append('\n');
						bianhao++;
					}
				}
			}
		}
		catch (Exception ex)
		{
			sb.Append("写文件失败：").Append(ex.GetType().Name).Append(' ').Append(ex.Message).Append('\n');
			sb.Append("已生成目录 ").Append(totalDir).Append(" 个、方案 ").Append(totalFa).Append(" 个。\n");
			return sb.ToString();
		}

		sb.Append("生成位置：").Append(baseDir).Append('\n');
		sb.Append("属性循环：").Append(attrs.Count).Append(" 个（模10/模12 且不带干支变化）\n");
		sb.Append("项数循环：4~6 项 × 连对循环：3~28 对 = 78 个/属性\n");
		sb.Append("样例：\n").Append(detail);
		sb.Append("共生成了").Append(totalDir).Append("个目录,").Append(totalFa).Append("个方案.\n");
		sb.Append("（文件名里的「N项」用数字代替源码 m_anXiangshu 的项数简称，其余内容与母方案一致，只改了窗口设置值。）\n");
		return sb.ToString();
	}

	// ---------------------------------------------------------------- 目录连算

	public static string DirSeries(XyFuncContext ctx)
	{
		if (ctx == null) return "目录连算：上下文为空。";
		StringBuilder sb = new StringBuilder();
		sb.Append("目录连算（MuluFanganLianshuan）\n");

		int totalTerms = ctx.Terms > 0 ? ctx.Terms : 10;
		int dir = XyW2Engine.NormDir(ctx.Dir);
		List<XyVerify.Row> rows = ctx.Rows;
		int end = (rows == null || rows.Count == 0) ? 0 : Math.Min(Math.Max(0, ctx.EndIndex), rows.Count - 1);

		string folder = FindDirectory(ctx.Input);
		List<string> files = new List<string>();
		if (folder != null)
		{
			try
			{
				files.AddRange(Directory.GetFiles(folder, "*.fan", SearchOption.AllDirectories));
			}
			catch (Exception ex)
			{
				sb.Append("列目录失败：").Append(ex.Message).Append('\n');
			}
			sb.Append("目录：").Append(folder).Append('\n');
		}
		else
		{
			foreach (string raw in (ctx.Input == null ? "" : ctx.Input).Replace("\r", "").Split('\n'))
			{
				string line = raw.Trim();
				if (line.Length == 0) continue;
				if (line.IndexOf(".fan", StringComparison.OrdinalIgnoreCase) < 0) continue;
				files.Add(line);
			}
			sb.Append("目录：输入里没有可读目录，按列出的方案文件处理\n");
		}
		files.Sort(StringComparer.OrdinalIgnoreCase);
		sb.Append("方案数：").Append(files.Count).Append(" 个\n\n");
		if (files.Count == 0)
		{
			sb.Append("没有可连算的方案文件。\n");
			return sb.ToString();
		}

		// TiquModeSelectLianshuan：连算的提取方式由窗口7 参数决定（本版用参数A：1..13，0=不提取）
		XyFanStep tiquStep = new XyFanStep();
		tiquStep.ResultMake = (ctx.ParamA >= 1 && ctx.ParamA <= 13) ? ctx.ParamA : 0;
		tiquStep.QuZhuiduo = ctx.ParamB > 0 ? 1 : 0;
		tiquStep.QuZhuiduoWeishu = 1;
		tiquStep.QuZhuishao = 0;
		tiquStep.QuZhongjian = 0;
		sb.Append("提取方式：").Append(tiquStep.ResultMake == 0 ? "不提取" : XyFanNames.ResultMakeName(tiquStep.ResultMake)).Append('\n');
		sb.Append("期次范围：").Append(XyW2Engine.PeriodText(rows != null && rows.Count > 0 ? rows[Math.Max(0, end - totalTerms + 1)] : null))
		  .Append(" ~ ").Append(XyW2Engine.PeriodText(rows != null && rows.Count > 0 ? rows[end] : null))
		  .Append("，共 ").Append(totalTerms).Append(" 期\n\n");

		int start = end - totalTerms + 1;
		if (start < 1) start = 1;

		for (int pos = start; pos <= end && pos < (rows == null ? 0 : rows.Count); pos++)
		{
			int fanganCount = 0, tiquCount = 0;
			XyZhu parent = new XyZhu();
			StringBuilder probs = new StringBuilder();
			foreach (string file in files)
			{
				XyFanScheme scheme = XyFanScheme.Load(file);
				if (scheme.Root == null) { probs.Append("    ").Append(Path.GetFileName(file)).Append("：").Append(scheme.Error).Append('\n'); continue; }
				XyFanRun run = new XyFanRun();
				run.Rows = rows;
				run.Dir = dir;
				run.Terms = totalTerms;
				run.Scheme = scheme;
				XyZhu z = run.Run(pos, dir);
				if (z == null || z.F[XyZhu.FieldType] < 0)
				{
					probs.Append("    ").Append(Path.GetFileName(file)).Append("：方案无效");
					if (run.Gaps.Count > 0) probs.Append("（").Append(run.Gaps[0]).Append("）");
					probs.Append('\n');
					continue;
				}
				fanganCount++;
				XyZhu t = tiquStep.ResultMake > 0 ? XyFanTiqu.Tiqu(z, tiquStep) : z;
				if (t != null && t.F[XyZhu.FieldType] >= 0)
				{
					tiquCount++;
					int type = (int)t.F[XyZhu.FieldType];
					int mod = XyClassTables.Mods[type];
					for (int i = 1; i <= mod && i < 55; i++) parent.F[i] += t.F[i];
					parent.F[XyZhu.FieldType] = t.F[XyZhu.FieldType];
				}
			}
			string cur = XyW2Engine.PeriodText(rows[pos]);
			sb.Append(cur).Append("[目录方案连算,共有").Append(files.Count).Append("个方案,")
			  .Append(fanganCount).Append("个有效,").Append(tiquCount).Append("个能提取,提取结果:\n");
			if (parent.F[XyZhu.FieldType] >= 0)
			{
				parent.F[XyZhu.FieldDir] = dir;
				parent.F[XyZhu.FieldPos] = pos;
				int type = (int)parent.F[XyZhu.FieldType];
				sb.Append(XyClassValue.NameOf(type)).Append(',').Append(XyW2Engine.DirName(dir)).Append(":\n");
				sb.Append(XyFanTiqu.ShowTongji(parent, rows, pos, true, false));
			}
			else
			{
				sb.Append("无提取\n");
			}
			if (probs.Length > 0) sb.Append(probs);
			sb.Append('\n');
		}
		return sb.ToString();
	}

	// ------------------------------------------------------------ 方案结果提取

	public static string ResultExtract(XyFuncContext ctx)
	{
		if (ctx == null) return "方案结果提取：上下文为空。";
		StringBuilder sb = new StringBuilder();
		sb.Append("方案结果提取（MakeFanganJieguoTiqu + TiquTiaojianData）\n");

		List<XyFanResultText.Record> records = XyFanResultText.Parse(ctx.Input);
		if (records.Count == 0)
		{
			sb.Append("输入里没有方案结果记录。\n");
			sb.Append("格式：---------------[FALS0323] 开头，下面跟「〖N次〗:01,02,(2码)」数据行。\n");
			return sb.ToString();
		}

		int mode = (ctx.ParamA >= 1 && ctx.ParamA <= 13) ? ctx.ParamA : 1;
		XyFanStep step = new XyFanStep();
		step.ResultMake = mode;
		step.QuZhuiduo = 0;
		step.QuZhuishao = 0;
		step.QuZhongjian = 0;
		step.QuZhuiduoWeishu = 1;
		step.QuZhuishaoWeishu = 1;

		int dir = XyW2Engine.NormDir(ctx.Dir);
		sb.Append("提取方式：").Append(XyFanNames.ResultMakeName(mode)).Append("，")
		  .Append(XyW2Engine.DirName(dir)).Append("方向\n");
		sb.Append("识别到记录 ").Append(records.Count).Append(" 条\n\n");

		XyZhu sum = new XyZhu();
		int ok = 0;
		foreach (XyFanResultText.Record r in records)
		{
			XyZhu src = r.Zhu;
			if (src == null || src.F[XyZhu.FieldType] < 0) continue;
			src.F[XyZhu.FieldDir] = dir;
			src.F[XyZhu.FieldPos] = r.Pos;
			XyZhu outZhu = XyFanTiqu.Tiqu(src, step);
			if (outZhu == null || outZhu.F[XyZhu.FieldType] < 0) continue;
			ok++;
			int type = (int)outZhu.F[XyZhu.FieldType];
			int mod = XyClassTables.Mods[type];
			StringBuilder vals = new StringBuilder();
			int cnt = 0;
			for (int i = 1; i <= mod && i < 55; i++)
			{
				if (outZhu.F[i] == 0) continue;
				cnt++;
				if (cnt <= 12) vals.Append(XyW2Engine.ValueText(type, i, DateTime.Now.Year)).Append(',');
				sum.F[i]++;
			}
			if (cnt > 12) vals.Append("…");
			sb.Append("期次位置 ").Append(r.Pos.ToString("0000")).Append("：提取 ").Append(cnt).Append(" 项 ");
			sb.Append(vals).Append('\n');
		}
		sb.Append('\n');
		sb.Append("有效记录 ").Append(ok).Append(" 条，合计 ").Append(records.Count).Append(" 条\n");
		if (sum.F[XyZhu.FieldType] < 0 && ok > 0) sum.F[XyZhu.FieldType] = 0;
		if (ok > 0)
		{
			sb.Append("\n各位置被提取到的期数：\n");
			int type = 0;
			int mod = XyClassTables.Mods[type];
			for (int i = 1; i <= mod; i++)
			{
				if (sum.F[i] == 0) continue;
				sb.Append(XyW2Engine.ValueText(type, i, DateTime.Now.Year)).Append(' ').Append(sum.F[i]).Append(" 期\n");
			}
		}
		return sb.ToString();
	}

	// -------------------------------------------------------------- 送数据中心

	public static string ToDataCenter(XyFuncContext ctx)
	{
		if (ctx == null) return "送数据中心：上下文为空。";
		StringBuilder sb = new StringBuilder();
		sb.Append("送数据中心（MakeFanganJieguoToDataCenter）\n");

		List<XyFanResultText.Record> records = XyFanResultText.Parse(ctx.Input);
		if (records.Count == 0)
		{
			sb.Append("输入里没有方案结果记录。\n");
			return sb.ToString();
		}
		int dir = XyW2Engine.NormDir(ctx.Dir);
		sb.Append("方向：").Append(XyW2Engine.DirName(dir)).Append("，记录 ").Append(records.Count).Append(" 条\n\n");

		int ok = 0;
		long[] periods = new long[55];
		long[] times = new long[55];
		foreach (XyFanResultText.Record r in records)
		{
			XyZhu z = r.Zhu;
			if (z == null || z.F[XyZhu.FieldType] < 0) continue;
			ok++;
			for (int i = 1; i <= 49; i++)
			{
				if (z.F[i] <= 0) continue;
				periods[i]++;
				times[i] += z.F[i];
			}
		}
		sb.Append("送进数据中心的记录 ").Append(ok).Append(" 条。\n");
		sb.Append("号码  出现期数  累计次数  平均\n");
		for (int i = 1; i <= 49; i++)
		{
			if (periods[i] == 0) continue;
			double avg = (double)times[i] / periods[i];
			sb.Append(i.ToString("00")).Append("    ").Append(periods[i]).Append(" 期    ")
			  .Append(times[i]).Append(" 次    ").Append(avg.ToString("0.00")).Append('\n');
		}
		sb.Append("\n（数据中心本体 g_xiazhuDA1Cpu / SendDataCeterDuoqi 待移植，这里输出的是要送进去的那张表。）\n");
		return sb.ToString();
	}
}
