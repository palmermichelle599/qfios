using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace QFApp.Services;

/// <summary>
/// 本地模型管理：列出可用模型、断点续传下载、删除。
/// 模型放在 AppData/models 下，推理引擎接入后直接读这里的文件。
/// </summary>
public static class LocalModelStore
{
	public sealed class ModelInfo
	{
		public string Name = "";
		public string Url = "";
		public string FileName = "";
		public long SizeHint;        // 字节，0 表示未知
		public string Note = "";
	}

	private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

	public static string Dir
	{
		get
		{
			string d = Path.Combine(FileSystem.AppDataDirectory, "models");
			Directory.CreateDirectory(d);
			return d;
		}
	}

	/// <summary>内置候选模型（都是 GGUF 量化版，手机上能跑的小尺寸）。</summary>
	public static readonly List<ModelInfo> Builtin = new List<ModelInfo>
	{
		new ModelInfo
		{
			Name = "Qwen2.5-0.5B-Instruct Q4",
			FileName = "qwen2.5-0.5b-instruct-q4_k_m.gguf",
			SizeHint = 398_000_000,
			Note = "最小可用，约 400 MB，回答简单问题",
			Urls = new[]
			{
				"https://hf-mirror.com/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/qwen2.5-0.5b-instruct-q4_k_m.gguf",
				"https://www.modelscope.cn/models/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/master/qwen2.5-0.5b-instruct-q4_k_m.gguf",
				"https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/qwen2.5-0.5b-instruct-q4_k_m.gguf"
			}
		},
		new ModelInfo
		{
			Name = "Qwen2.5-1.5B-Instruct Q4",
			FileName = "qwen2.5-1.5b-instruct-q4_k_m.gguf",
			SizeHint = 1_100_000_000,
			Note = "效果明显更好，约 1.1 GB",
			Urls = new[]
			{
				"https://hf-mirror.com/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf",
				"https://www.modelscope.cn/models/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/master/qwen2.5-1.5b-instruct-q4_k_m.gguf",
				"https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf"
			}
		}
	};

	public static string PathOf(ModelInfo m) => Path.Combine(Dir, m.FileName);

	public static bool IsDownloaded(ModelInfo m)
	{
		try
		{
			string p = PathOf(m);
			if (!File.Exists(p)) return false;
			if (m.SizeHint <= 0) return true;
			return new FileInfo(p).Length >= m.SizeHint * 0.98;
		}
		catch
		{
			return false;
		}
	}

	public static long DownloadedBytes(ModelInfo m)
	{
		try
		{
			string p = PathOf(m);
			return File.Exists(p) ? new FileInfo(p).Length : 0;
		}
		catch
		{
			return 0;
		}
	}

	public static List<string> Installed()
	{
		List<string> list = new List<string>();
		try
		{
			foreach (string f in Directory.GetFiles(Dir, "*.gguf")) list.Add(Path.GetFileName(f));
		}
		catch
		{
		}
		return list;
	}

	/// <summary>断点续传下载。progress 回调 0..1。</summary>
	public static async Task<string> DownloadAsync(ModelInfo m, IProgress<double> progress, CancellationToken ct)
	{
		string path = PathOf(m);
		long have = File.Exists(path) ? new FileInfo(path).Length : 0;

		HttpResponseMessage resp = null;
		Exception last = null;
		foreach (string url in (m.Urls != null && m.Urls.Length > 0 ? m.Urls : new[] { "" }))
		{
			if (string.IsNullOrEmpty(url)) continue;
			try
			{
				HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
				if (have > 0) req.Headers.Range = new RangeHeaderValue(have, null);
				resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
				if (!resp.IsSuccessStatusCode) { last = new Exception("HTTP " + (int)resp.StatusCode); resp.Dispose(); resp = null; continue; }
				break;
			}
			catch (Exception ex)
			{
				last = ex;
				resp = null;
			}
		}
		if (resp == null) throw last ?? new Exception("所有下载地址都失败");
		using HttpResponseMessage hold = resp;

		long total = (resp.Content.Headers.ContentLength ?? 0) + (have > 0 ? have : 0);
		if (total <= 0) total = m.SizeHint;

		using Stream src = await resp.Content.ReadAsStreamAsync(ct);
		using FileStream dst = new FileStream(path, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);

		byte[] buf = new byte[1 << 20];
		long got = have;
		while (true)
		{
			int n = await src.ReadAsync(buf, 0, buf.Length, ct);
			if (n <= 0) break;
			await dst.WriteAsync(buf, 0, n, ct);
			got += n;
			if (total > 0) progress?.Report(Math.Min(1.0, (double)got / total));
		}
		progress?.Report(1.0);
		return path;
	}

	public static void Delete(ModelInfo m)
	{
		try
		{
			string p = PathOf(m);
			if (File.Exists(p)) File.Delete(p);
		}
		catch
		{
		}
	}
}
