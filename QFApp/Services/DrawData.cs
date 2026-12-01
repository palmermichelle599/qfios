using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace QFApp.Services;

/// <summary>开奖数据：优先用手机本地已更新的副本，其次用包内随附的记录。</summary>
public static class DrawData
{
	// 远端（仓库里的原始文件，每天更新这一份即可）
	public const string RemoteUrl =
		"https://raw.githubusercontent.com/palmermichelle599/qfios/main/QFApp/Resources/Raw/qf/q00011.txt";

	// 国内加速镜像
	public const string MirrorUrl =
		"https://ghproxy.net/https://raw.githubusercontent.com/palmermichelle599/qfios/main/QFApp/Resources/Raw/qf/q00011.txt";

	public const string Bundled = "qf/q00011.txt";

	public static string LocalPath
	{
		get { return System.IO.Path.Combine(FileSystem.AppDataDirectory, "q00011.txt"); }
	}

	/// <summary>读取当前使用的数据：本地更新过的优先，否则用包内自带。</summary>
	public static async Task<string> LoadAsync()
	{
		try
		{
			if (System.IO.File.Exists(LocalPath))
			{
				return await System.IO.File.ReadAllTextAsync(LocalPath);
			}
		}
		catch
		{
		}
		using System.IO.Stream stream = await FileSystem.OpenAppPackageFileAsync(Bundled);
		using System.IO.StreamReader reader = new System.IO.StreamReader(stream);
		return await reader.ReadToEndAsync();
	}

	/// <summary>联网更新；有新数据返回 true。失败或没变化返回 false。</summary>
	public static async Task<bool> UpdateAsync()
	{
		string text = await TryGetAsync(RemoteUrl);
		if (string.IsNullOrEmpty(text))
		{
			text = await TryGetAsync(MirrorUrl);
		}
		if (string.IsNullOrEmpty(text) || text.Length < 1000)
		{
			return false;
		}
		string old = "";
		try
		{
			if (System.IO.File.Exists(LocalPath))
			{
				old = await System.IO.File.ReadAllTextAsync(LocalPath);
			}
		}
		catch
		{
		}
		if (old == text)
		{
			return false;
		}
		try
		{
			await System.IO.File.WriteAllTextAsync(LocalPath, text);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static async Task<string> TryGetAsync(string url)
	{
		try
		{
			using HttpClient http = new HttpClient();
			http.Timeout = TimeSpan.FromSeconds(20);
			http.DefaultRequestHeaders.Add("User-Agent", "QFApp/1.0");
			return await http.GetStringAsync(url);
		}
		catch
		{
			return null;
		}
	}
}
