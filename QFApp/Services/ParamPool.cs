using System;
using System.Collections.Generic;

namespace QFApp.Services;

/// <summary>参数池：按类分组，可自由勾选（对应原版「参数选择」）。</summary>
public static class ParamPool
{
	public sealed class Group
	{
		public string Name;
		public List<int> Ids = new List<int>();
	}

	public static readonly List<Group> Groups = new List<Group>();
	public static readonly HashSet<int> Selected = new HashSet<int>();

	/// <summary>扩展池选中项：下标对应 XyAttr.AllNames（368 属性 + 108 参数）× 7 位置。</summary>
	public static readonly HashSet<int> SelectedXy = new HashSet<int>();

	static ParamPool()
	{
		Add("基本参数", "期数合", "期数尾", "期合尾", "总分合", "总分尾", "总合尾", "总分数", "上期数");
		Add("合尾参数", "一合尾", "二合尾", "三合尾", "四合尾", "五合尾", "六合尾", "特合尾", "总合尾", "期合尾");
		Add("尾数参数", "平一尾", "平二尾", "平三尾", "平四尾", "平五尾", "平六尾", "特码尾", "总分尾", "期数尾");
		Add("生肖参数", "平一肖", "平二肖", "平三肖", "平四肖", "平五肖", "平六肖", "特码肖");
		Add("头数参数", "平一头", "平二头", "平三头", "平四头", "平五头", "平六头", "特码头");
		Add("波色参数", "平一波", "平二波", "平三波", "平四波", "平五波", "平六波", "特码波");
		Add("五行参数", "一五行", "二五行", "三五行", "四五行", "五五行", "六五行", "特五行");
		Add("号码参数", "平码一", "平码二", "平码三", "平码四", "平码五", "平码六", "特码数");
		Add("段码参数", "平一段", "平二段", "平三段", "平四段", "平五段", "平六段", "特码段");
		Add("肖位参数", "一肖位", "二肖位", "三肖位", "四肖位", "五肖位", "六肖位", "特肖位");
		Add("合数参数", "平一合", "平二合", "平三合", "平四合", "平五合", "平六合", "特码合");
		BuildPartitionGroups();
		Reset();
	}


	private static readonly string[] POS = { "一", "二", "三", "四", "五", "六", "特" };

	/// <summary>把「计算项定义」的 22 组 × 7 位置 加进可勾选池。</summary>
	private static void BuildPartitionGroups()
	{
		for (int gi = 0; gi < PartitionData.Count; gi++)
		{
			Group g = new Group();
			g.Name = PartitionData.Groups[gi] + "(扩展)";
			for (int pi = 0; pi < 7; pi++)
			{
				int idx;
				if (MxyEngine.TryIdx(PartitionData.Groups[gi] + "-" + POS[pi], out idx))
				{
					g.Ids.Add(idx);
				}
			}
			if (g.Ids.Count > 0) Groups.Add(g);
		}
	}

	private static void Add(string name, params string[] attrs)
	{
		Group g = new Group();
		g.Name = name;
		foreach (string a in attrs)
		{
			int idx;
			if (MxyEngine.TryIdx(a, out idx))
			{
				g.Ids.Add(idx);
			}
		}
		if (g.Ids.Count > 0)
		{
			Groups.Add(g);
		}
	}

	/// <summary>
	/// 默认勾选 —— 与桌面版 XY\参数选择\默认选择.csx 完全一致的 48 个（该文件里正好 48 个 1）：
	///   平码一~六 / 特码数 / 总分数 / 上期数     0..8
	///   合尾 一~期合尾 / 平一尾 平二尾          12..22
	///   平三尾~期数尾 / 平一肖~特码肖          23..36
	///   头数 平一~特码头                        51..57
	///   波色 平一~特码波                        65..71
	/// 之前按分组顺序凑前 48 个，会混进重复项（总合尾/期合尾在两组里都有）导致实际不满 48。
	/// </summary>
	private static readonly int[] DefaultIds =
	{
		0, 1, 2, 3, 4, 5, 6, 7, 8,
		12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22,
		23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36,
		51, 52, 53, 54, 55, 56, 57,
		65, 66, 67, 68, 69, 70, 71
	};

	/// <summary>恢复默认：勾满原版的 48 个参数（和原版截图「已选 48 个」一致）。</summary>
	public static void Reset()
	{
		Selected.Clear();
		foreach (int id in DefaultIds) Selected.Add(id);
	}

	public static int Count
	{
		get { return Selected.Count; }
	}

	/// <summary>扩展池（XyAttr.AllNames）已选条数。</summary>
	public static int CountXy
	{
		get { return SelectedXy.Count; }
	}

	public static long ComboCount
	{
		get
		{
			long n = Selected.Count;
			return n * (n - 1) * (n - 2) / 6;
		}
	}

	/// <summary>按指定项数算组合数。</summary>
	public static long ComboCountFor(int k)
	{
		long n = Selected.Count;
		if (k <= 0 || k > n) return 0;
		long r = 1;
		for (int i = 0; i < k; i++)
		{
			r = r * (n - i) / (i + 1);
		}
		return r;
	}

	/// <summary>把勾选的参数按 k 项组合展开成公式。</summary>
	public static List<int[]> BuildCombos(int k)
	{
		List<int> ids = new List<int>(Selected);
		ids.Sort();
		List<int[]> list = new List<int[]>();
		if (k <= 0 || k > ids.Count) return list;
		int[] cur = new int[k];
		Combine(ids, 0, cur, 0, k, list);
		return list;
	}

	private static void Combine(List<int> ids, int start, int[] cur, int depth, int k, List<int[]> outList)
	{
		if (depth == k)
		{
			outList.Add((int[])cur.Clone());
			return;
		}
		for (int i = start; i <= ids.Count - (k - depth); i++)
		{
			cur[depth] = ids[i];
			Combine(ids, i + 1, cur, depth + 1, k, outList);
		}
	}

	/// <summary>把勾选的参数按三项组合展开成公式。</summary>
	public static List<int[]> BuildTriples()
	{
		return BuildCombos(3);
	}
}
