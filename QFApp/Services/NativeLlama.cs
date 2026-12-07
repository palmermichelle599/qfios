using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if QF_LOCAL_ENGINE
using System.Runtime.InteropServices;
#endif

namespace QFApp.Services;

#if QF_LOCAL_ENGINE

/// <summary>
/// 本地推理（llama.cpp）。只有本地引擎专用构建（定义 QF_LOCAL_ENGINE 并链接 libqf）才会编进 App。
/// 常规构建用下面的空实现，避免链接 __Internal 符号失败。
/// </summary>
public static class NativeLlama
{
	private const string Lib = "__Internal";

	[DllImport(Lib, EntryPoint = "qf_load")]
	private static extern IntPtr Load(string path, int nCtx, int nThreads);

	[DllImport(Lib, EntryPoint = "qf_generate")]
	private static extern int QfGenerate(IntPtr handle, string prompt, int maxTokens,
		byte[] outBuf, int outCap, IntPtr cb, IntPtr ud);

	[DllImport(Lib, EntryPoint = "qf_free")]
	private static extern void Free(IntPtr handle);

	[DllImport(Lib, EntryPoint = "qf_context_size")]
	private static extern int QfContextSize(IntPtr handle);

	private static IntPtr _handle = IntPtr.Zero;
	private static string _loadedPath = "";
	private static readonly object Gate = new object();

	public static bool EngineLinked
	{
		get
		{
			try
			{
				return QfContextSize(IntPtr.Zero) == 0;
			}
			catch
			{
				return false;
			}
		}
	}

	public static string ModelPath()
	{
		try
		{
			// 用户选过的优先（模型页「使用」按钮）
			string want = "";
			try { want = Microsoft.Maui.Storage.Preferences.Get("local_model_file", ""); } catch { }
			if (!string.IsNullOrEmpty(want))
			{
				string p = Path.Combine(LocalModelStore.Dir, want);
				if (File.Exists(p) && new FileInfo(p).Length > 20L * 1024 * 1024) return p;
			}
			// 没选过就挑最大的那个（3B 优先于 1.5B，别默默用小的）
			string best = "";
			long bestLen = 0;
			foreach (string f in Directory.GetFiles(LocalModelStore.Dir, "*.gguf"))
			{
				long len = new FileInfo(f).Length;
				if (len > 20L * 1024 * 1024 && len > bestLen) { best = f; bestLen = len; }
			}
			return best;
		}
		catch
		{
		}
		return "";
	}

	public static bool IsAvailable => EngineLinked && ModelPath().Length > 0;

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

	public static string Generate(string prompt, int maxTokens, Action<string> onPiece)
	{
		lock (Gate)
		{
			if (_handle == IntPtr.Zero) return null;
			byte[] buf = new byte[64 * 1024];
			int n = QfGenerate(_handle, prompt, maxTokens, buf, buf.Length, IntPtr.Zero, IntPtr.Zero);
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

#else

/// <summary>
/// 常规构建的占位实现：没有链接本地推理库，一切返回「不可用」，
/// 上层自动回落到「资料检索 + 联网 API」。
/// </summary>
public static class NativeLlama
{
	public static bool EngineLinked => false;

	public static bool IsAvailable => false;

	public static string ModelPath() => "";

	public static Task<bool> EnsureLoadedAsync(int nCtx = 2048) => Task.FromResult(false);

	public static string Generate(string prompt, int maxTokens, Action<string> onPiece) => null;

	public static void Unload()
	{
	}
}

#endif
