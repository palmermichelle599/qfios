using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Controls;
using QFApp.Services.HeCai.mvcs.model;
using QFApp.Services.HeCai.mvcs.model.enums.tm_tool;
using QFApp.Services.HeCai.mvcs.model.tm_tool;
using QFApp.Services.HeCai.utils;
using QFApp.Services.HeCai.utils.statics;
using QFApp.Services.HeCai.public_lib.utils;

namespace QFApp.Services.HeCai.mvcs.controller.tm_tool;

public class StatisticationModeController
{
	private readonly string[] Splits = new string[8] { "(:", " ", ",", ".", ":", ";", "；", "、" };

	private List<string[]> parenthesesGroups = new List<string[]>
	{
		new string[2] { "<", ">" },
		new string[2] { "（", "）" },
		new string[2] { "(", ")" },
		new string[2] { "〈", "〉" },
		new string[2] { "﹛", "﹜" },
		new string[2] { "『", "』" },
		new string[2] { "〖", "〗" },
		new string[2] { "[", "]" },
		new string[2] { "《", "》" },
		new string[2] { "﹝", "﹞" },
		new string[2] { "〔", "〕" },
		new string[2] { "{", "}" },
		new string[2] { "【", "】" },
		new string[2] { "︵", "︶" },
		new string[2] { "︷", "︸" },
		new string[2] { "︿", "﹀" },
		new string[2] { "︹", "︺" },
		new string[2] { "︽", "︾" },
		new string[2] { "﹁", "﹂" },
		new string[2] { "﹃", "﹄" },
		new string[2] { "︻", "︼" }
	};

	private List<string> numListToStringList<T>(List<T> numlist)
	{
		List<string> list = new List<string>();
		for (int i = 0; i < numlist.Count; i++)
		{
			list.Add(numlist[i].ToString().PadLeft(2, '0'));
		}
		return list;
	}

	private string numListToFormatStr<T>(List<T> numlist, bool showTotal)
	{
		List<string> list = numListToStringList(numlist);
		if (showTotal)
		{
			return $"{string.Join(' ', list)}(共{list.Count}码)";
		}
		return string.Join(' ', list) ?? "";
	}

	private string statFormat<T>(string formatTitle, int calculateNum, List<T> numList1, List<T> numList2, bool showTotal)
	{
		string value = numListToFormatStr(numList1, showTotal);
		string value2 = numListToFormatStr(numList2, showTotal);
		return $"【{formatTitle}】(总次数:{calculateNum}次)\r\n〖00次〗{value}\r\n〖01次〗{value2}";
	}

	public async void Build(bool isFullNumedReduction, bool isFilterParenthesesContent)
	{
		string input = MyGlobalData.Instance.InputData.Trim();
		input = Regex.Replace(input, "\\r?|\\r", "");
		if (isFilterParenthesesContent)
		{
			for (int i = 0; i < parenthesesGroups.Count; i++)
			{
				string[] array = parenthesesGroups[i];
				string pattern = "\\" + array[0] + "(.*?)\\" + array[1];
				input = Regex.Replace(input, pattern, string.Empty);
			}
		}
		else
		{
			for (int j = 0; j < parenthesesGroups.Count; j++)
			{
				string[] array2 = parenthesesGroups[j];
				input = input.Replace(array2[0], "").Replace(array2[1], "");
			}
		}
		if (input.Length > 0)
		{
			List<CategoryEnum> tmpCategorys = new List<CategoryEnum>();
			MyGlobalData.Instance.TmpResultModelList.Clear();
			ObservableCollection<string> tmpResult = new ObservableCollection<string>();
			string inputData = new StringBuilder(input).ToString();
			getFormatedFromCategory("生肖统计", ref inputData, MyGlobalData.Instance.ZodiacCategoryListForTongji, ref tmpResult, ref tmpCategorys, (string a, string b) =>
			{
				List<string> list5 = BallTool.ReadOnlyZodiacLabels.ToList();
				int num6 = list5.IndexOf(a);
				return (list5.IndexOf(b) < num6) ? 1 : (-1);
			});
			getFormatedFromCategory("单双统计", ref inputData, MyGlobalData.Instance.SingleOrDoubleCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("大小统计", ref inputData, MyGlobalData.Instance.BigOrLowCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("半单双统计", ref inputData, MyGlobalData.Instance.HalfSingleOrDoubleCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("合单双统计", ref inputData, MyGlobalData.Instance.MergeSingleOrDoubleCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("合大小统计", ref inputData, MyGlobalData.Instance.MergeBigOrLowCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("半波统计", ref inputData, MyGlobalData.Instance.HalfRgbCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("波色统计", ref inputData, MyGlobalData.Instance.RgbCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("半波统计", ref inputData, MyGlobalData.Instance.HalfRgbCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("头单双统计", ref inputData, MyGlobalData.Instance.HeadSingleOrDoubleCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("头数统计", ref inputData, MyGlobalData.Instance.HeadCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("尾数统计", ref inputData, MyGlobalData.Instance.TailCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("大小尾统计", ref inputData, MyGlobalData.Instance.BigOrLowTailCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("合尾数统计", ref inputData, MyGlobalData.Instance.MergeTailCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("合数统计", ref inputData, MyGlobalData.Instance.MergeCategoryList.Reverse2(), ref tmpResult, ref tmpCategorys, (string a, string b) =>
			{
				string s = Regex.Replace(a, "[^\\d]*", "");
				string s2 = Regex.Replace(b, "[^\\d]*", "");
				int result;
				int result2;
				return (!int.TryParse(s, out result) || !int.TryParse(s2, out result2)) ? 1 : ((result > result2) ? 1 : (-1));
			});
			getFormatedFromCategory("五行统计", ref inputData, MyGlobalData.Instance.FiveElementCategoryList, ref tmpResult, ref tmpCategorys, (string a, string b) =>
			{
				List<string> list5 = new List<string> { "金", "木", "水", "火", "土" };
				int num6 = list5.IndexOf(a);
				return (list5.IndexOf(b) < num6) ? 1 : (-1);
			});
			getFormatedFromCategory("家禽统计", ref inputData, MyGlobalData.Instance.PoultryOrBeastCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("段数统计", ref inputData, MyGlobalData.Instance.PartCategoryList, ref tmpResult, ref tmpCategorys);
			getFormatedFromCategory("门数统计", ref inputData, MyGlobalData.Instance.DoorCategoryList, ref tmpResult, ref tmpCategorys);
			Dictionary<string, uint> numDics = new Dictionary<string, uint>();
			Dictionary<uint, List<string>> dictionary = new Dictionary<uint, List<string>>();
			int totalCount = 0;
			computationFromNum(inputData, ref totalCount, ref numDics);
			for (int num = 0; num < tmpCategorys.Count; num++)
			{
				CategoryEnum category = tmpCategorys[num];
				List<uint> ballNumsFromCategory = BallManager.Instance.GetBallNumsFromCategory(category);
				totalCount += ballNumsFromCategory.Count;
				for (int num2 = 0; num2 < ballNumsFromCategory.Count; num2++)
				{
					string key = ballNumsFromCategory[num2].ToString().PadLeft(2, '0');
					if (!numDics.ContainsKey(key))
					{
						numDics[key] = 0u;
					}
					numDics[key]++;
				}
			}
			foreach (KeyValuePair<string, uint> item2 in numDics)
			{
				uint value = item2.Value;
				if (!dictionary.ContainsKey(value))
				{
					dictionary[value] = new List<string>();
				}
				dictionary[value].Add(item2.Key);
			}
			List<uint> list = dictionary.Keys.ToList();
			if (list.Count > 0)
			{
				list.Sort();
				List<string> list2 = numDics.Keys.ToList();
				List<string> list3 = new List<string>();
				int ballMaxNum = getBallMaxNum();
				for (uint num3 = 1u; num3 <= ballMaxNum; num3++)
				{
					string item = num3.ToString().PadLeft(2, '0');
					if (!list2.Contains(item))
					{
						list3.Add(item);
					}
				}
				StatisticationItemModel statisticationItemModel = new StatisticationItemModel
				{
					itemTitle = "号码统计",
					IsNum = true
				};
				if (list3.Count > 0)
				{
					statisticationItemModel.List.Add(new StatisticationModel
					{
						numKey = 0,
						numList = list3
					});
				}
				for (int num4 = 0; num4 < list.Count; num4++)
				{
					uint num5 = list[num4];
					List<string> list4 = dictionary[num5];
					if (list4.Count != 0)
					{
						list4.Sort();
						statisticationItemModel.List.Add(new StatisticationModel
						{
							numKey = (int)num5,
							numList = list4
						});
					}
				}
				if (isFullNumedReduction)
				{
					statisticationItemModel.ComputeFullNumedReduction();
				}
				statisticationItemModel.FormatResult();
				if (statisticationItemModel.List.Count > 0)
				{
					MyGlobalData.Instance.TmpResultModelList.Insert(0, statisticationItemModel);
				}
				await HeCaiNav.GoAsync("TmToolStatisticationModeResultPage");
			}
			else
			{
				await ((IAlert)Toast.Make("无统计条件", (ToastDuration)0, 14.0)).Show(default(CancellationToken));
			}
		}
		else
		{
			await ((IAlert)Toast.Make("无统计条件", (ToastDuration)0, 14.0)).Show(default(CancellationToken));
		}
	}

	private int getBallMaxNum()
	{
		int result = 49;
		switch (SettingOption.Instance.NumMode)
		{
		case ToolNumModeEnum._49码:
			result = 49;
			break;
		case ToolNumModeEnum._61码:
			result = 61;
			break;
		}
		return result;
	}

	private void _computationFromNum(string[] labels, ref int totalCount, ref Dictionary<string, uint> numDics, ref List<string> notComList)
	{
		for (int i = 0; i < labels.Length; i++)
		{
			string item = labels[i];
			if (uint.TryParse(labels[i], out var result))
			{
				if (result <= 49)
				{
					string key = result.ToString().PadLeft(2, '0');
					if (!numDics.ContainsKey(key))
					{
						numDics[key] = 0u;
					}
					numDics[key]++;
					totalCount++;
				}
			}
			else
			{
				notComList.Add(item);
			}
		}
	}

	private void getLabelsFromSplit(string inputData, ref List<uint> nums)
	{
		int ballMaxNum = getBallMaxNum();
		List<string> list = new List<string>();
		for (int i = 0; i < Splits.Length; i++)
		{
			if (!inputData.Contains(Splits[i]))
			{
				continue;
			}
			string[] array = inputData.Split(Splits[i]);
			foreach (string text in array)
			{
				if (uint.TryParse(text, out var result))
				{
					if (result <= ballMaxNum)
					{
						nums.Add(result);
					}
				}
				else
				{
					list.Add(text);
				}
			}
		}
		for (int k = 0; k < list.Count; k++)
		{
			getLabelsFromSplit(list[k], ref nums);
		}
	}

	private void computationFromNum(string inputData, ref int totalCount, ref Dictionary<string, uint> numDics)
	{
		foreach (KeyValuePair<uint, uint> item in StringToBallNumTool.GetNums2(inputData))
		{
			string key = item.Key.ToString().PadLeft(2, '0');
			uint value = item.Value;
			if (!numDics.ContainsKey(key))
			{
				numDics[key] = 0u;
			}
			numDics[key] += value;
			totalCount += (int)value;
		}
	}

	private void fullNumedReduction(ref Dictionary<string, uint> numDics)
	{
		uint num = 10000u;
		foreach (KeyValuePair<string, uint> numDic in numDics)
		{
			num = Math.Min(numDic.Value, num);
		}
		if (num < 2)
		{
			return;
		}
		num--;
		Dictionary<string, uint> dictionary = new Dictionary<string, uint>();
		foreach (KeyValuePair<string, uint> numDic2 in numDics)
		{
			dictionary[numDic2.Key] = numDic2.Value - num;
		}
		numDics = dictionary;
	}

	private string getFormatedFromCategory(string formatTitle, ref string inputData, ObservableCollection<CategorySelectedInfo> categoryList, ref ObservableCollection<string> tmpResult, ref List<CategoryEnum> tmpCategorys, Comparison<string> comparison = null)
	{
		StatisticationItemModel statisticationItemModel = new StatisticationItemModel
		{
			itemTitle = formatTitle
		};
		Dictionary<int, List<string>> dictionary = new Dictionary<int, List<string>>();
		int num = 0;
		for (int i = 0; i < categoryList.Count; i++)
		{
			string label = categoryList[i].Label;
			CategoryEnum value = categoryList[i].Value;
			int num2 = findStrCount(ref inputData, label);
			num += num2;
			if (!dictionary.ContainsKey(num2))
			{
				dictionary[num2] = new List<string>();
			}
			dictionary[num2].Add(label);
			for (int j = 0; j < num2; j++)
			{
				tmpCategorys.Add(value);
			}
		}
		List<string> list = new List<string>();
		List<int> list2 = dictionary.Keys.ToList();
		list2.Sort();
		if (list2.Count < 2 && list2[0] == 0)
		{
			return "";
		}
		for (int k = 0; k < list2.Count; k++)
		{
			int num3 = list2[k];
			List<string> list3 = dictionary[num3];
			if (list3.Count != 0)
			{
				if (comparison == null)
				{
					list3.Sort();
				}
				else
				{
					list3.Sort(comparison);
				}
				statisticationItemModel.List.Add(new StatisticationModel
				{
					numKey = num3,
					numList = list3
				});
			}
		}
		statisticationItemModel.FormatResult();
		if (num > 0)
		{
			MyGlobalData.Instance.TmpResultModelList.Add(statisticationItemModel);
		}
		string text = $"【{formatTitle}】(总次数:{num}次)\r\n{string.Join("\r\n", list.ToArray())}";
		tmpResult.Add(text);
		return text;
	}

	private int _findStrCount(string[] labels, string fStr)
	{
		int num = 0;
		for (int i = 0; i < labels.Length; i++)
		{
			if (labels[i] == fStr)
			{
				num++;
			}
		}
		return num;
	}

	private int findStrCount(ref string inputData, string fStr)
	{
		int num = 0;
		for (int num2 = inputData.IndexOf(fStr); num2 != -1; num2 = inputData.IndexOf(fStr))
		{
			num++;
			inputData = inputData.Remove(num2, fStr.Length);
		}
		return num;
	}
}
