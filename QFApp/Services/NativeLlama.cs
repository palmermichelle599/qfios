using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QFApp.Services;

/// <summary>
/// 本地推理（llama.cpp）。原生静态库由 CI 编进 App，符号在 __Internal 里。
/// 没有模型 / 库没链接时，IsAvailable 返回 false，调用方回落到联网模式。
/// </summary>
public static class NativeLlama
{
	private const string Lib = "__Internal";

	[DllImport(Lib, EntryPoint = "qf_load")]
	private static extern IntPtr Load(string path, int nCtx, int nThreads);

	[DllImport(Lib, EntryPoint = "qf_generate")]
	private static extern int Generate(IntPtr handle, string prompt, int maxTokens,
		byte[] outBuf, int outCap, IntPtr cb, IntPtr ud);

	[DllImport(Lib, EntryPoint = "qf_free")]
	private static extern void Free(IntPtr handle);

	private static IntPtr _handle = IntPtr.Zero;
	private static string _loadedPath = "";
	private static readonly object Gate = new object();

	public static bool EngineLinked
	{
		get
		{
			try
			{
				// 触发一次符号解析：库没链接会抛 DllNotFoundException / EntryPointNotFoundException
				return NativeProbe();
			}
			catch
			{
				return false;
			}
		}
	}

	private static bool NativeProbe()
	{
		// qf_context_size 是纯函数，传 0 返回 0；能调用到就说明符号在
		return QfContextSize(IntPtr.Zero) == 0;
	}

	[DllImport(Lib, EntryPoint = "qf_context_size")]
	private static extern int QfContextSize(IntPtr handle);

	public static string ModelPath()
	{
		try
		{
			foreach (string f in Directory.GetFiles(LocalModelStore.Dir, "*.gguf"))
			{
				Info2 info = new Info2 { Name = Path.GetFileName(f), FileName = Path.GetFileName(f) };
				if (new FileInfo(f).Length > 50L * 1024 * 1024) return f;
			}
		}
		catch
		{
		}
		return "";
	}

	private sealed class Info2
	{
		public string Name = "";
		public string FileName = "";
	}

	public static bool IsAvailable => EngineLinked && ModelPath().Length > 0;

	/// <summary>载入模型（同一路径只载一次）。</summary>
	public static Task<bool> EnsureLoadedAsync(int nCtx = 2048)
	{
		return Task.Run(() =>
		{
			string path = ModelPath();
			if (path.Length == 0) return false;
			lock (Gate)
			{
				if (_handle != IntPtr.Zero && _loadedPath == path) return true;
				if (_handle != IntPtr.Zero) { Free(_handle); _handle = IntPtr.Zero; }
				_handle = Load(path, nCtx, Math.Max(2, Environment.ProcessorCount - 1));
				_loadedPath = path;
				return _handle != IntPtr.Zero;
			}
		});
	}

	/// <summary>同步生成；onPiece 逐段回调。返回完整文本，失败返回 null。</summary>
	public static string Generate(string prompt, int maxTokens, Action<string> onPiece)
	{
		lock (Gate)
		{
			if (_handle == IntPtr.Zero) return null;
			byte[] buf = new byte[64 * 1024];
			int n = Generate(_handle, prompt, maxTokens, buf, buf.Length, IntPtr.Zero, IntPtr.Zero);
			if (n < 0) return null;
			int len = Array.IndexOf(buf, (byte)0);
			if (len < 0) len = buf.Length;
			string text = Encoding.UTF8.GetString(buf, 0, len);
			onPiece?.Invoke(text);
			return text;
		}
	}

	public static void Unload()
	{
		lock (Gate)
		{
			if (_handle != IntPtr.Zero) { Free(_handle); _handle = IntPtr.Zero; _loadedPath = ""; }
		}
	}
}
