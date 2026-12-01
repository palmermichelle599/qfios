using System;
using System.Collections.Generic;

namespace QFApp.Services;

/// <summary>
/// 9 个窗口的功能规格 —— 逐条抄自原版说明书 assets/help/window1..9.txt。
///
/// 作用：界面上「功能」下拉里的名字必须和原版一致，缺的功能也要显示出来并标注未实现，
/// 而不是用一个笼统的按钮糊过去。
/// </summary>
public sealed class WindowSpec
{
	public string Mode;        // 内部路由键
	public string Title;       // 窗口名
	public string Desc;        // 一句话说明
	public string[] Funcs;     // 功能列表（原版命名）
	public string ParamAHint;  // 参数A 提示；null = 该窗口不显示
	public string ParamBHint;  // 参数B 提示
	public string[] Options;   // 复选框选项

	/// <summary>(1)=需要参数A，(2)=需要参数A与B</summary>
	public static int NeedArgs(string func)
	{
		if (func.EndsWith("(2)")) return 2;
		if (func.EndsWith("(1)")) return 1;
		return 0;
	}

	public static string CleanName(string func)
	{
		int i = func.LastIndexOf('(');
		return i > 0 ? func.Substring(0, i) : func;
	}
}

public static class WindowSpecs
{
	public static readonly WindowSpec[] All =
	{
		new WindowSpec
		{
			Mode = "query",
			Title = "窗口1 · 公式查询",
			Desc = "从海量参数组合中找出满足“近期对错”要求的公式",
			Funcs = new[]
			{
				"查询", "球模查询", "区域查询", "极限", "球模极限", "区域极限",
				"挑一计算", "百里计算", "生成杂项数据", "杂项分析", "杂项极限", "宁静数据",
				"级别挑选", "球模级别挑选", "区域级别挑选", "文件级别挑选", "清临时库"
			},
			ParamAHint = "参数A（对错期数等）",
			ParamBHint = "参数B（可选）",
			Options = new[] { "排除相同 N 期公式", "强制使用参数", "取数值项" }
		},
		new WindowSpec
		{
			Mode = "verify",
			Title = "窗口2 · 公式验证",
			Desc = "验证一条或一批公式在最近 N 期的对错，给出连中/连错/命中率",
			Funcs = new[]
			{
				"验证", "球模验证", "定位验证",
				"批量验证", "球模批量验证", "定位批量验证",
				"公式挑选(1)", "公式变异(2)"
			},
			ParamAHint = "参数A（如 总对>=5 且 总对<=6）",
			ParamBHint = "参数B（变异时: 1=变常数 0=不变）",
			Options = new[] { "无详细信息", "显码次" }
		},
		new WindowSpec
		{
			Mode = "batch",
			Title = "窗口3 · 批量计算",
			Desc = "对公式库批量计算指定期数，并按号码出现次数汇总",
			Funcs = new[]
			{
				"批量", "球模批量", "区域批量",
				"文件批量", "文件球模批量", "文件区域批量",
				"目录批量", "目录球模批量", "目录区域批量",
				"分公式(2)", "球模分公式(2)", "区域分公式(2)",
				"文件分公式(2)", "球模文件分公式(2)", "区域文件分公式(2)",
				"打开分公式目录"
			},
			ParamAHint = "参数A（分公式: 最小命中期数）",
			ParamBHint = "参数B（分公式: 最大命中期数）",
			Options = new[] { "显码次", "无详细信息", "排除相同 N 期公式" }
		},
		new WindowSpec
		{
			Mode = "stats",
			Title = "窗口4 · 号码统计",
			Desc = "围绕「属性值 ↔ 号码」的查看、筛选、转换与统计",
			Funcs = new[]
			{
				"删除少于A的行(1)", "删除括号", "过滤号码", "过滤属性", "属性表",
				"近期统计(1)", "连中极限(1)", "连错极限(1)", "全属性",
				"属性换号码", "号码换属性", "生肖换肖位", "历史同出(1)",
				"不规则号码统计", "生成随机属性(2)"
			},
			ParamAHint = "参数A（期数 / 次数下限）",
			ParamBHint = "参数B（生成随机属性时用）",
			Options = new[] { "强制号码", "分属性显示", "显示码次" }
		},
		new WindowSpec
		{
			Mode = "synth",
			Title = "窗口5 · 结果综合",
			Desc = "把其他窗口输出的文本合并、分组、提取，或转换特殊格式",
			Funcs = new[]
			{
				"直接分组统计", "旋转分组统计", "生成固定号码分组",
				"固定号码连中围", "固定号码连错围", "牛牛数据换XY格式"
			},
			ParamAHint = "参数A",
			ParamBHint = "参数B",
			Options = new[] { "显码次", "详细信息", "强制号码" }
		},
		new WindowSpec
		{
			Mode = "group",
			Title = "窗口6 · 分组功能",
			Desc = "把公式或结果文本分成若干小组，逐组分析后按条件提取并汇总",
			Funcs = new[]
			{
				"分组提取(1)", "球模分组提取(1)", "区域分组提取(1)",
				"文件分组提取(1)", "目录分组提取(1)",
				"文件分组", "文本同位提取(1)"
			},
			ParamAHint = "参数A（提取组合条件，如 绝对同位=1）",
			ParamBHint = "参数B",
			Options = new[] { "显示原始数据", "显示提取数据", "显示汇总数据" }
		},
		new WindowSpec
		{
			Mode = "random",
			Title = "窗口8 · 随机公式",
			Desc = "按设定范围随机生成公式库，或在通用/专用格式间转换",
			Funcs = new[]
			{
				"开始生成公式库", "生成公式库到指定目录",
				"文件转换专用库", "文件转换通用库",
				"目录转换专用库", "目录转换通用库"
			},
			ParamAHint = "参数A（库数）",
			ParamBHint = "参数B（每库条数）",
			Options = new[] { "专用库(.xyk)", "排除相同 N 期公式" }
		},
	};

	public static WindowSpec Of(string mode)
	{
		foreach (WindowSpec s in All)
		{
			if (s.Mode == mode) return s;
		}
		return All[0];
	}

	/// <summary>当前已实现的功能（其余在原版存在但本版未实现，界面会明确标注）。</summary>
	/// <summary>
	/// 真正按原版移植完、能给出正确结果的功能（其余会被拦下并提示未实现，不会拿兜底逻辑糊弄）。
	/// 新增一个功能记得同时在这里登记，否则界面会一直显示「未实现」。
	/// </summary>
	public static readonly HashSet<string> Implemented = new HashSet<string>
	{
		"验证",                 // GetXyGongshiYangzhengData 26008（2026 实盘 11 期逐行核对）
		"球模验证",             // GetXyGongshiYangzhengDataM49 26186
		"定位验证",             // GetXyGongshiYangzhengDataDaizhuang 25826
		"直接分组统计",          // MakeXy5ZhijieFenzu 46271
		"删除括号",             // MakeXy4DeleteKuohao 26754
		"过滤号码",             // MakeXy4Guolu 26813
		"过滤属性",             // MakeXy4GuoluShuxing 26912
		"号码换属性",           // MakeXy4HaomaToShuxing 27456
		"属性换号码",           // MakeXy4ShuxingToHaoma 34456
		"生肖换肖位",           // MakeXy4ShengxiaoToXiaowei 34360
		"属性表",               // MakeXy4Shuxinglist 34674
		"全属性",               // 同上
	};
}
