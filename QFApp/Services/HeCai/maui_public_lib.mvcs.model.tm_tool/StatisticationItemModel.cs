using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using QFApp.Services.HeCai.model;

namespace QFApp.Services.HeCai.mvcs.model.tm_tool;

public class StatisticationItemModel : BaseViewModelV2
{
	public required string itemTitle;

	private bool isNum;

	private string result = "";

	public List<StatisticationModel> List = new List<StatisticationModel>();

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? copyContentCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private RelayCommand? resetContentCommand;

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	private AsyncRelayCommand? addToNotesCommand;

	public string Result
	{
		get
		{
			return result;
		}
		set
		{
			SetProperty<string>(ref result, value, "Result");
		}
	}

	public bool IsNum
	{
		get
		{
			return isNum;
		}
		set
		{
			isNum = value;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand CopyContentCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected Obj, but got Unknown
			//IL_0023: Expected Obj, but got Unknown
			AsyncRelayCommand obj = copyContentCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)CopyContent);
				AsyncRelayCommand val2 = val;
				copyContentCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IRelayCommand ResetContentCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected Obj, but got Unknown
			//IL_0023: Expected Obj, but got Unknown
			RelayCommand obj = resetContentCommand;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand((Action)ResetContent);
				RelayCommand val2 = val;
				resetContentCommand = val;
				obj = val2;
			}
			return (IRelayCommand)(object)obj;
		}
	}

	[GeneratedCode("CommunityToolkit.Mvvm.SourceGenerators.RelayCommandGenerator", "8.4.0.0")]
	[ExcludeFromCodeCoverage]
	public IAsyncRelayCommand AddToNotesCommand
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected Obj, but got Unknown
			//IL_0023: Expected Obj, but got Unknown
			AsyncRelayCommand obj = addToNotesCommand;
			if (obj == null)
			{
				AsyncRelayCommand val = new AsyncRelayCommand((Func<Task>)AddToNotes);
				AsyncRelayCommand val2 = val;
				addToNotesCommand = val;
				obj = val2;
			}
			return (IAsyncRelayCommand)(object)obj;
		}
	}

	public void FormatResult()
	{
		List<string> list = new List<string>();
		int num = 0;
		string text = "次";
		string tongJiResultSeparator = SettingOption.Instance.TongJiResultSeparator;
		if (tongJiResultSeparator != " ")
		{
			text = "";
		}
		for (int i = 0; i < List.Count; i++)
		{
			StatisticationModel statisticationModel = List[i];
			string[] array = statisticationModel.numList.ToArray();
			if (statisticationModel.numKey > 0)
			{
				num += array.Length * statisticationModel.numKey;
			}
			string text2 = "〖" + statisticationModel.numKey.ToString().PadLeft(2, '0') + text + "〗";
			if (tongJiResultSeparator != " ")
			{
				text2 += ":";
			}
			string text3 = string.Join(tongJiResultSeparator, array);
			if (IsNum)
			{
				list.Add($"{text2}{text3} (共{array.Length}码)");
			}
			else
			{
				list.Add(text2 + text3);
			}
		}
		Result = $"【{itemTitle}】(总次数:{num}次)\r\n{string.Join("\r\n", list)}\r\n";
	}

	public void ComputeFullNumedReduction()
	{
		if (List.Count == 0)
		{
			return;
		}
		int num = -1;
		if (List[0].numKey == 0)
		{
			return;
		}
		for (int i = 0; i < List.Count; i++)
		{
			if (List[i].numKey != 0)
			{
				num = ((num != -1) ? Math.Min(List[i].numKey, num) : List[i].numKey);
			}
		}
		if (num != -1)
		{
			for (int j = 0; j < List.Count; j++)
			{
				List[j].numKey -= num;
			}
		}
	}

	private async Task CopyContent()
	{
		if (string.IsNullOrEmpty(Result))
		{
			await ((IAlert)Toast.Make("内容为空", (ToastDuration)0, 14.0)).Show(default(CancellationToken));
			return;
		}
		DateTime now = DateTime.Now;
		string textAsync = $"好彩头挑码助手 安卓版{now.Year}\rhttp://www.81788.com\r\n\r\n{Result}\r\n\r\n[{now.ToString("yyyy/M/d HH:mm:ss")}]";
		await Clipboard.Default.SetTextAsync(textAsync);
		await ((IAlert)Toast.Make("复制成功", (ToastDuration)0, 14.0)).Show(default(CancellationToken));
	}

	private void ResetContent()
	{
		FormatResult();
	}

	private async Task AddToNotes()
	{
		DateTime now = DateTime.Now;
		string input = $"好彩头挑码助手 安卓版{now.Year}\r\nhttp://www.81788.com\r\n\r\n{Result}\r\n\r\n[{now.ToString("yyyy/M/d HH:mm:ss")}]";
		NoteBookModel.Instance.Add(input);
		NoteBookModel.Instance.Save();
		await ((IAlert)Toast.Make("添加备忘录成功", (ToastDuration)0, 14.0)).Show(default(CancellationToken));
	}
}
