using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QFApp.Services;

/// <summary>
/// 抓取规则（脚本化）：一条规则描述「抓哪个站、怎么找链接、怎么取条目、遇到什么停、怎么统计」。
/// 存在 App 数据目录 scrape_rules.json，可增删改，不用改代码。
/// </summary>
public sealed class ScrapeRule
{
	public string Name { get; set; } = "";
	public string Url { get; set; } = "";
	/// <summary>列表页里链接的正则（第 1 组是 href）</summary>
	public string ListPattern { get; set; } = "";
	/// <summary>正文条目正则：第 1 组期号、第 2 组人名、第 3 组取值</summary>
	public string ItemPattern { get; set; } = "";
	/// <summary>兜底条目正则：第 1 组人名、第 2 组取值</summary>
	public string ItemPattern2 { get; set; } = "";
	/// <summary>看到这个词就停止深挖</summary>
	public string StopKeyword { get; set; } = "";
	public string PeriodPattern { get; set; } = @"(\d+)\s*期";
	/// <summary>取值长度校验，0 表示不校验</summary>
	public int ValueLength { get; set; }
	/// <summary>统计用全集（如 12 生肖 / 0-9 尾数），空表示不统计</summary>
	public string Universe { get; set; } = "";
	public string StatsTitle { get; set; } = "";
	/// <summary>true = 同一个人在不同期算不同条目（回溯抓取用）</summary>
	public bool KeyByPeriod { get; set; }
	/// <summary>理论命中率（四肖 33.33、三肖 25、五肖 41.67、八肖 66.67、九肖 75）</summary>
	public double TheoryPct { get; set; } = 33.33;
	public string TheoryLabel { get; set; } = "12选4";
	/// <summary>列表翻页模板（含 {0}），例如 https://x/list/p/{0}.html</summary>
	public string ListNext { get; set; } = "";
	/// <summary>列表最多翻多少页</summary>
	public int ListMaxPages { get; set; } = 30;
	/// <summary>第二个站点（可选；填了就双站合并统计）</summary>
	public string Url2 { get; set; } = "";
	public string StopKeyword2 { get; set; } = "";

	[JsonIgnore]
	public bool StatsZodiac => !string.IsNullOrEmpty(Universe);

	public static string FilePath
	{
		get
		{
			string dir = Microsoft.Maui.Storage.FileSystem.AppDataDirectory;
			Directory.CreateDirectory(dir);
			return Path.Combine(dir, "scrape_rules.json");
		}
	}

	private static readonly JsonSerializerOptions JsonOpt = new()
	{
		WriteIndented = true,
		Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static List<ScrapeRule> Load()
	{
		try
		{
			string f = FilePath;
			if (File.Exists(f))
			{
				string s = File.ReadAllText(f);
				List<ScrapeRule> list = JsonSerializer.Deserialize<List<ScrapeRule>>(s);
				if (list != null && list.Count > 0) return list;
			}
		}
		catch
		{
		}
		List<ScrapeRule> builtin = Builtin();
		Save(builtin);
		return builtin;
	}

	public static void Save(List<ScrapeRule> list)
	{
		try
		{
			File.WriteAllText(FilePath, JsonSerializer.Serialize(list, JsonOpt));
		}
		catch
		{
		}
	}

	/// <summary>按名字片段找规则：先看用户保存的 scrape_rules.json，没有再退回内置规则（老存档里没有新规则）。</summary>
	public static ScrapeRule Find(string namePart)
	{
		try
		{
			if (string.IsNullOrEmpty(namePart)) return null;
			foreach (ScrapeRule r in Load())
			{
				if (r != null && (r.Name ?? "").Contains(namePart)) return r;
			}
		}
		catch
		{
		}
		try
		{
			foreach (ScrapeRule r in Builtin())
			{
				if (r != null && (r.Name ?? "").Contains(namePart)) return r;
			}
		}
		catch
		{
		}
		return null;
	}

	// 常用正则片段（逐字字符串，避免转义出错）
	private const string ListPat = @"href=[""']([^""']*(?:show|article)\.aspx\?id=\d+)[""']";
	private const string NamePat = @"[〖【\[]?\s*([\u4e00-\u9fa5A-Za-z0-9]{2,10})\s*[〗】\]]?";
	private const string ZodiacBody = @"[鼠牛虎兔龙蛇马羊猴鸡狗猪]";

	/// <summary>内置规则。</summary>
	public static List<ScrapeRule> Builtin()
	{
		string four = ZodiacBody + "{4})(?!" + ZodiacBody + ")";
		string five = ZodiacBody + "{5})(?!" + ZodiacBody + ")";
		string eight = ZodiacBody + "{8})";
		string nine = ZodiacBody + "{9})";

		return new List<ScrapeRule>
		{
			new ScrapeRule
			{
				Name = "四肖收割机（48zl）",
				Url = "https://48zl.net/article/list.aspx?id=75",
				ListPattern = ListPat,
				ItemPattern = @"(\d+)\s*期\s*[〖【]?\s*([\u4e00-\u9fa5A-Za-z0-9]{2,10})\s*[〗】]?\s*(?:四肖)?\s*[:：]\s*[〖【]?\s*(" + four,
				ItemPattern2 = NamePat + @"\s*(?:四肖)?\s*[:：]\s*[〖【]?\s*(" + four,
				StopKeyword = "听其自流",
				ValueLength = 4,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "四肖出场概率",
				TheoryPct = 33.33,
				TheoryLabel = "12选4"
			},
			new ScrapeRule
			{
				Name = "三肖回溯（48zl）",
				Url = "https://48zl.net/article/show.aspx?id=2147466718",
				ListPattern = ListPat,
				ItemPattern = @"(\d+)\s*期[\s\S]{0,80}?" + NamePat + @"\s*(?:参赛)?三肖\s*[:：]?\s*[〖【\[]?\s*(" + ZodiacBody + "{3})(?!" + ZodiacBody + ")",
				ItemPattern2 = NamePat + @"\s*(?:参赛)?三肖\s*[:：]?\s*[〖【\[]?\s*(" + ZodiacBody + "{3})(?!" + ZodiacBody + ")",
				StopKeyword = "轰动三省",
				ValueLength = 3,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "三肖出场概率",
				KeyByPeriod = true,
				TheoryPct = 25.0,
				TheoryLabel = "12选3"
			},
			new ScrapeRule
			{
				Name = "五肖回溯（48zl）",
				Url = "https://48zl.net/article/show.aspx?id=2147466718",
				ListPattern = ListPat,
				ItemPattern = @"(\d+)\s*期[\s\S]{0,80}?" + NamePat + @"\s*(?:参赛)?五肖\s*[:：]?\s*[〖【\[]?\s*(" + five,
				ItemPattern2 = NamePat + @"\s*(?:参赛)?五肖\s*[:：]?\s*[〖【\[]?\s*(" + five,
				StopKeyword = "轰动三省",
				ValueLength = 5,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "五肖出场概率",
				KeyByPeriod = true,
				TheoryPct = 41.67,
				TheoryLabel = "12选5"
			},
			new ScrapeRule
			{
				Name = "八肖收割机（48kj）",
				Url = "https://48kj.vip/list.aspx?id=77",
				ListPattern = ListPat,
				ItemPattern = NamePat + @"\s*(?:八肖|八码|八肖中特)?\s*[:：]\s*[〖【]?\s*([鼠牛虎兔龙蛇马羊猴鸡狗猪\s、，,]{4,60})",
				ItemPattern2 = "",
				StopKeyword = "一夜秋风",
				ValueLength = 8,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "八肖出场概率",
				TheoryPct = 66.67,
				TheoryLabel = "12选8"
			},
			new ScrapeRule
			{
				Name = "九肖（48zl）",
				Url = "https://48zl.net/article/list.aspx?id=77",
				ListPattern = ListPat,
				ItemPattern = @"(\d+)\s*期\s*[〖【]?\s*([\u4e00-\u9fa5A-Za-z0-9]{2,10})\s*[〗】]?\s*(?:九肖)?\s*[:：]\s*[〖【]?\s*(" + nine,
				ItemPattern2 = NamePat + @"\s*(?:九肖)?\s*[:：]\s*[〖【]?\s*(" + nine,
				StopKeyword = "唯唯诺诺",
				ValueLength = 9,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "九肖出场概率",
				TheoryPct = 75.0,
				TheoryLabel = "12选9"
			},
			new ScrapeRule
			{
				Name = "双站九肖（48zl + 139266）",
				Url = "https://48zl.net/article/list.aspx?id=77",
				StopKeyword = "唯唯诺诺",
				Url2 = "https://139266.com/article/list.aspx?id=279",
				StopKeyword2 = "欣欣宝贝",
				ListPattern = ListPat,
				ItemPattern = @"(\d+)\s*期\s*[〖【]?\s*([\u4e00-\u9fa5A-Za-z0-9]{2,10})\s*[〗】]?\s*(?:九肖)?\s*[:：]\s*[〖【]?\s*(" + nine,
				ItemPattern2 = NamePat + @"\s*(?:九肖)?\s*[:：]\s*[〖【]?\s*(" + nine,
				ValueLength = 9,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "九肖出场概率",
				TheoryPct = 75.0,
				TheoryLabel = "12选9"
			},
			new ScrapeRule
			{
				Name = "四肖全自动（5705755）",
				Url = "https://aa.5705755.com/Article/ar_list/id/75/p/2.html",
				ListNext = "https://aa.5705755.com/Article/ar_list/id/75/p/{0}.html",
				ListMaxPages = 40,
				ListPattern = "href=[\"']([^\"']*?/ar_content/id/\\d+/[^\"']*?)[\"']",
				ItemPattern = "",
				ItemPattern2 = "([\\u4e00-\\u9fa5A-Za-z0-9]{2,12})[^\\u4e00-\\u9fa5A-Za-z0-9]{0,20}(?:四肖|参赛四肖|四 肖)[^\\u4e00-\\u9fa5]{0,25}([鼠牛虎兔龙蛇马羊猴鸡狗猪]{4})(?![鼠牛虎兔龙蛇马羊猴鸡狗猪])",
				StopKeyword = "蠢弱木鸡",
				PeriodPattern = "(\\d+)\\s*期",
				ValueLength = 4,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "四肖出场概率",
				TheoryPct = 33.33,
				TheoryLabel = "12选4"
			},
			new ScrapeRule
			{
				// 澳门资料站的「①肖中特」：列表页只有最新一期，每个条目链到一个专栏详情页，
				// 详情页里一行一个历史期（343期:『专栏①肖』【兔】开 ?? 准），取该期那一行即可。
				// 统计在「三/四/五肖统计」页里选「一肖」模式，用 Services/YiXiaoScraper.cs 跑；
				// 这里的 Url / ListPattern 就是抓取源，页面不写死地址。
				Name = "一肖（澳门①肖中特 am1x）",
				Url = "https://aa.5705755.com/Article/am1x",
				ListPattern = "href=[\"']([^\"']*?/am1xinfo/id/\\d+\\.html)[\"'][^>]*>([^<]{0,160})</a>",
				ItemPattern = @"(\d+)\s*期\s*[:：]\s*『([^』]{1,16}?)①肖』\s*[【\[]?\s*([鼠牛虎兔龙蛇马羊猴鸡狗猪])",
				ItemPattern2 = "",
				StopKeyword = "",
				PeriodPattern = @"(\d+)\s*期",
				ValueLength = 1,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "一肖出场概率",
				TheoryPct = 8.33,
				TheoryLabel = "12选1"
			},
			new ScrapeRule
			{
				Name = "尾数连抓（多站）",
				Url = "",
				ListPattern = "",
				ItemPattern = @"(\d+)\s*期[\s\S]{0,60}?[〖【\[]\s*((?:\d+尾[，,]?)+)\s*[\]]",
				ItemPattern2 = @"(\d+)\s*期[\s\S]{0,60}?[〖【\[]\s*([\d\s，,.]{2,20})",
				StopKeyword = "",
				ValueLength = 0,
				Universe = "0123456789",
				StatsTitle = "尾数热度统计",
				TheoryPct = 0,
				TheoryLabel = "按来源数"
			}
		};
	}
}
