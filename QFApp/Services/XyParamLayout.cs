using System;
using System.Collections.Generic;

namespace QFApp.Services;

/// <summary>
/// 原版逍遥「参数类型 / 参数状态」的排列（见公式查询窗口）：
/// 参数类型分 11 组，参数状态按 平码一… 的顺序列出。
/// 界面的属性选择列表按这个顺序分组显示，方便和逍遥对照。
/// </summary>
public static class XyParamLayout
{
	public sealed class Group
	{
		public string Title = "";
		public string[] Items = new string[0];
	}

	/// <summary>逍遥公式查询窗口「参数类型」里的分组顺序。</summary>
	public static readonly string[] TypeOrder = new string[]
	{
		"基本参数", "开奖日期", "合尾参数", "尾数参数", "生肖参数",
		"排位生肖", "段码参数", "头数参数", "五行参数", "波色参数", "合数参数",
	};

	/// <summary>按逍遥的分组给出每一项参数名（用于界面分组标题 + 条目）。</summary>
	public static readonly Group[] Groups = new Group[]
	{
		new Group { Title = "基本参数", Items = new string[] {
			"平码一", "平码二", "平码三", "平码四", "平码五", "平码六",
			"特码数", "总分数", "上期数" } },
		new Group { Title = "开奖日期", Items = new string[] {
			"开奖年", "开奖月", "开奖日" } },
		new Group { Title = "合尾参数", Items = new string[] {
			"一合尾", "二合尾", "三合尾", "四合尾", "五合尾", "六合尾",
			"特合尾", "总合尾", "期合尾" } },
		new Group { Title = "尾数参数", Items = new string[] {
			"平一尾", "平二尾", "平三尾", "平四尾", "平五尾", "平六尾",
			"特码尾", "期数尾" } },
		new Group { Title = "生肖参数", Items = new string[] {
			"平一肖", "平二肖", "平三肖", "平四肖", "平五肖", "平六肖", "特码肖" } },
		new Group { Title = "排位生肖", Items = new string[] {
			"一肖位", "二肖位", "三肖位", "四肖位", "五肖位", "六肖位",
			"特肖位", "期肖位" } },
		new Group { Title = "段码参数", Items = new string[] {
			"平一段", "平二段", "平三段", "平四段", "平五段", "平六段", "特码段" } },
		new Group { Title = "头数参数", Items = new string[] {
			"平一头", "平二头", "平三头", "平四头", "平五头", "平六头", "特码头" } },
		new Group { Title = "五行参数", Items = new string[] {
			"平一五行", "平二五行", "平三五行", "平四五行", "平五五行", "平六五行", "特码五行" } },
		new Group { Title = "波色参数", Items = new string[] {
			"平一波", "平二波", "平三波", "平四波", "平五波", "平六波", "特码波" } },
		new Group { Title = "合数参数", Items = new string[] {
			"平一合", "平二合", "平三合", "平四合", "平五合", "平六合", "特码合" } },
	};

	/// <summary>所有参数名，按逍遥的分组顺序展开成一条线。</summary>
	public static string[] Flat()
	{
		List<string> list = new List<string>();
		foreach (Group g in Groups)
		{
			foreach (string s in g.Items) list.Add(s);
		}
		return list.ToArray();
	}
}
