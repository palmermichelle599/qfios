using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QFApp.Services;

/// <summary>
/// 抓取规则（脚本化）：一个规则描述「抓哪个站、怎么找链接、怎么取条目、遇到什么停、怎么统计」。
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
	/// <summary>统计用全集（如 12 生肖），空表示不统计</summary>
	public string Universe { get; set; } = "";
	public string StatsTitle { get; set; } = "";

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

	/// <summary>内置规则：四肖收割机。</summary>
	public static List<ScrapeRule> Builtin()
	{
		return new List<ScrapeRule>
		{
			new ScrapeRule
			{
				Name = "四肖收割机（48zl）",
				Url = "https://48zl.net/article/list.aspx?id=75",
				ListPattern = "href=[\"']([^\"']*(?:show|article)\\.aspx\\?id=\\d+)[\"']",
				ItemPattern = "(\\d+)\\s*期\\s*[〖【]?\\s*([\\u4e00-\\u9fa5A-Za-z0-9]{2,10})\\s*[〗】]?\\s*(?:四肖)?\\s*[:：]\\s*[〖【]?\\s*([鼠牛虎兔龙蛇马羊猴鸡狗猪]{4})(?![鼠牛虎兔龙蛇马羊猴鸡狗猪])",
				ItemPattern2 = "[〖【]?\\s*([\\u4e00-\\u9fa5A-Za-z0-9]{2,10})\\s*[〗】]?\\s*(?:四肖)?\\s*[:：]\\s*[〖【]?\\s*([鼠牛虎兔龙蛇马羊猴鸡狗猪]{4})(?![鼠牛虎兔龙蛇马羊猴鸡狗猪])",
				StopKeyword = "听其自流",
				PeriodPattern = "(\\d+)\\s*期",
				ValueLength = 4,
				Universe = "鼠牛虎兔龙蛇马羊猴鸡狗猪",
				StatsTitle = "四肖出场概率"
			}
		};
	}
}
