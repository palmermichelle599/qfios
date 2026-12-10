using System;
using System.Collections.Generic;

namespace QFApp.Services;

/// <summary>
/// .fan（逍遥/MXY 方案）读写 —— 字节保真模型。
///
/// 结构（已由 fan_parse.py 差分确认）：
///   0    magic "TGFNP\0\0\0"
///   +12  u32 容量
///   +20  u32 sec1 偏移（步骤区之后）
///   +28  u32 sec2 偏移
///   +36  u32 sec3 偏移
///   +176 u16 0, +178 u16 = 步骤数 + 1
///   +180 起，每条步骤记录 100 字节
///      +0x10 u8 类别(0x02)
///      +0x11 u8 指令类（0..9）
///      +0x12 u16 动作码
///      +0x14 起 dword 参数序列（最多 20 个）
///
/// 设计原则：**只改指定字段，其余字节原样保留**，所以读进来不改再存回去是逐字节相同的，
/// 也就不会破坏方案里我们还没解出来的部分。
/// </summary>
public sealed class FanFile
{
	public const int HeaderStepsOffset = 178;
	public const int StepStart = 180;
	public const int StepSize = 100;
	public const int ParamOffset = 0x14;
	public const int MaxParams = 20;      // (100 - 0x14) / 4

	public sealed class Step
	{
		public int Index;          // 0 基
		public int Offset;         // 在文件中的起始偏移
		public int Sub;            // 指令类
		public int Act;            // 动作码
		public int[] Params;       // 参数 dword

		public string ClassName => FanNames.ClassNames.TryGetValue(Sub, out string c) ? c : ("类" + Sub);

		public string ActionName
		{
			get
			{
				if (Sub == 7 && FanNames.BasicOps.TryGetValue(Act, out string b)) return b.TrimStart('.');
				if (FanNames.Actions.TryGetValue(Sub * 1000 + Act, out string n)) return n.TrimStart('.');
				return "#" + Act.ToString("X2");
			}
		}

		public string Text(int number)
		{
			List<string> ps = new List<string>();
			foreach (int v in Params)
			{
				if (v != 0) ps.Add(v.ToString());
			}
			string param = ps.Count == 0 ? "" : "    参数[" + string.Join(", ", ps) + "]";
			return number + ". " + ClassName + "." + ActionName + param;
		}
	}

	public readonly List<Step> Steps = new List<Step>();
	public byte[] Data { get; private set; }
	public string Path { get; set; }
	/// <summary>磁盘格式：老格式（1024 参数槽）/ 扩展格式（多一块扩展区）。</summary>
	public XyFanFormat Format { get; private set; }
	public string FormatName { get { return Format == XyFanFormat.Extended ? "扩展格式" : "老格式"; } }
	/// <summary>解析说明（格式判别、扩展区里找到几张参数表等），给界面/日志看。</summary>
	public readonly List<string> Notes = new List<string>();

	public static bool IsFan(byte[] data)
	{
		return data != null && data.Length >= StepStart
			&& data[0] == (byte)'T' && data[1] == (byte)'G' && data[2] == (byte)'F'
			&& data[3] == (byte)'N' && data[4] == (byte)'P';
	}

	/// <summary>
	/// 读方案。**读不出来就抛异常**（带具体原因），不再静默返回空方案：
	/// 以前树读失败会退化成「按 180 起、u16@178 条数」的兜底，扩展格式上会读出一堆假步骤。
	/// </summary>
	public static FanFile Load(byte[] data)
	{
		if (!IsFan(data)) throw new InvalidOperationException("不是有效的 .fan 方案文件（缺少 TGFNP 头）");
		FanFile f = new FanFile();
		f.Data = (byte[])data.Clone();
		f.Format = XyFanScheme.DetectFormat(data, out string fmtWhy);

		// 步骤区起点是 anHead[11]（文件头 80 字节），不是固定的 180；
		// 步骤条数也没有单独字段，按「根 → 左子树 → 右子树」递归读，所以直接借 XyFanScheme 的树解析。
		XyFanScheme scheme = XyFanScheme.LoadBytes(data);
		if (scheme.Root == null)
		{
			string why = string.IsNullOrEmpty(scheme.Error) ? "步骤树读取失败（原因未知）" : scheme.Error;
			throw new InvalidOperationException("解析 .fan 失败：" + why + "（" + fmtWhy + "）");
		}
		f.Format = scheme.Format;
		f.Notes.AddRange(scheme.Notes);

		foreach (XyFanStep s in scheme.Flat)
		{
			if (s.Offset < 0 || s.Offset + StepSize > data.Length) continue;
			FanFile.Step step = new FanFile.Step
			{
				Index = s.Index,
				Offset = s.Offset,
				Sub = s.Window,
				Act = s.WorkType,
				Params = new int[MaxParams]
			};
			for (int k = 0; k < MaxParams; k++)
			{
				step.Params[k] = BitConverter.ToInt32(data, s.Offset + ParamOffset + k * 4);
			}
			f.Steps.Add(step);
		}
		if (f.Steps.Count == 0) throw new InvalidOperationException("解析 .fan 失败：一条步骤也没读出来");
		return f;
	}

	public byte[] Save()
	{
		return (byte[])Data.Clone();
	}

	// ---------- 修改（只打补丁） ----------

	public void SetParam(int stepIndex, int paramIndex, int value)
	{
		if (stepIndex < 0 || stepIndex >= Steps.Count) return;
		if (paramIndex < 0 || paramIndex >= MaxParams) return;
		Step s = Steps[stepIndex];
		s.Params[paramIndex] = value;
		Patch(s.Offset + ParamOffset + paramIndex * 4, value);
	}

	public void SetAct(int stepIndex, int act)
	{
		if (stepIndex < 0 || stepIndex >= Steps.Count) return;
		Step s = Steps[stepIndex];
		s.Act = act;
		Data[s.Offset + 0x12] = (byte)(act & 0xFF);
		Data[s.Offset + 0x13] = (byte)((act >> 8) & 0xFF);
	}

	public void SetSub(int stepIndex, int sub)
	{
		if (stepIndex < 0 || stepIndex >= Steps.Count) return;
		Step s = Steps[stepIndex];
		s.Sub = sub;
		Data[s.Offset + 0x11] = (byte)(sub & 0xFF);
	}

	private void Patch(int off, int value)
	{
		byte[] b = BitConverter.GetBytes(value);
		for (int i = 0; i < 4; i++) Data[off + i] = b[i];
	}

	/// <summary>改过没有（与原文件逐字节比较；调用方自己留原份）。</summary>
	public static bool Differs(byte[] a, byte[] b)
	{
		if (a == null || b == null || a.Length != b.Length) return true;
		for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return true;
		return false;
	}

	/// <summary>翻译成可读步骤文本（与原 FanTranslator 输出一致）。</summary>
	public string Translate()
	{
		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		sb.AppendLine("方案步骤：" + Steps.Count + " 步");
		sb.AppendLine();
		for (int i = 0; i < Steps.Count; i++)
		{
			sb.AppendLine(Steps[i].Text(i + 1));
		}
		return sb.ToString();
	}
}
