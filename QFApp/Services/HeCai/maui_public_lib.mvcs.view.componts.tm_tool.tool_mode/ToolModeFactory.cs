using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using QFApp.Services.HeCai.mvcs.model.enums.tm_tool;
using QFApp.Services.HeCai.mvcs.model.tm_tool;
using QFApp.Services.HeCai.utils;

namespace QFApp.Services.HeCai.mvcs.view.componts.tm_tool.tool_mode;

public class ToolModeFactory : SingleInstance<ToolModeFactory>
{
	private static Dictionary<ToolModeEnum, I_ToolMode> toolModeControlMap = new Dictionary<ToolModeEnum, I_ToolMode>();

	private Grid? toolBox;

	public Grid? ToolBox
	{
		get
		{
			return toolBox;
		}
		set
		{
			if (toolBox == value)
			{
				return;
			}
			toolBox = value;
			foreach (KeyValuePair<ToolModeEnum, I_ToolMode> item in toolModeControlMap)
			{
				IList<IView> children = ((Layout)toolBox).Children;
				I_ToolMode value2 = item.Value;
				children.Add((IView)((value2 is ContentView) ? value2 : null));
			}
		}
	}

	public I_ToolMode CreateTool(ToolModeEnum toolMode)
	{
		if (!toolModeControlMap.ContainsKey(toolMode))
		{
			switch (toolMode)
			{
			case ToolModeEnum.挑码:
				toolModeControlMap[toolMode] = new Tool_TiaoMa();
				break;
			case ToolModeEnum.筛选:
				toolModeControlMap[toolMode] = new Tool_SaiXuan();
				break;
			case ToolModeEnum.统计器:
				toolModeControlMap[toolMode] = new Tool_TongJi();
				break;
			}
			if (ToolBox != null && toolModeControlMap[toolMode] != null)
			{
				IList<IView> children = ((Layout)ToolBox).Children;
				I_ToolMode i_ToolMode = toolModeControlMap[toolMode];
				children.Add((IView)((i_ToolMode is ContentView) ? i_ToolMode : null));
				toolModeControlMap[toolMode].IsVisible = false;
			}
		}
		return toolModeControlMap[toolMode];
	}

	public I_ToolMode ShowTool(ToolModeEnum toolMode)
	{
		CreateTool(toolMode);
		foreach (KeyValuePair<ToolModeEnum, I_ToolMode> kv in toolModeControlMap)
		{
			if (kv.Key == toolMode)
			{
				MyGlobalData.Instance.ToolModeChanging = true;
				Task.Run(async () =>
				{
					kv.Value.ReloadFroToolMode();
					MainThreadStaticClass.InvokeOnMainThread(() =>
					{
						kv.Value.IsVisible = true;
						MyGlobalData.Instance.ToolModeChanging = false;
					});
				});
			}
			else
			{
				kv.Value.IsVisible = false;
			}
		}
		return toolModeControlMap[toolMode];
	}
}
