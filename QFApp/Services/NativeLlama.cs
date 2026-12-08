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

	/// <summary>最近一次加载失败的原因（给界面显示用）。</summary>
	public static string LastError = "";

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
			// 模型太大 + Metal 会把显存/内存打满，iOS 直接杀进程（表现为闪退，没有异常可捕）。
			// 这里先按「模型大小 vs 物理内存」做个硬性检查，宁可提示也不要崩。
			try
			{
				if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
				{
					long modelBytes = new System.IO.FileInfo(path).Length;
					long mem = 0;
#if IOS
					mem = (long)Foundation.NSProcessInfo.ProcessInfo.PhysicalMemory;
#endif
					if (mem > 0 && modelBytes > mem * 0.42)
					{
						LastError = "模型太大（" + (modelBytes / 1048576) + " MB），本机内存 " + (mem / 1048576)
							+ " MB，直接加载会闪退。请换更小的模型（1B~3B 的 Q4），或改用在线 API。";
						return false;
					}
				}
			}
			catch
			{
			}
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
			if (_handle == IntPtr.Zero) { LastErrorCode = -1; return null; }
			byte[] buf = new byte[64 * 1024];
			int n = QfGenerate(_handle, prompt, maxTokens, buf, buf.Length, IntPtr.Zero, IntPtr.Zero);
			LastErrorCode = n;
			if (n <= 0) return n == 0 ? "" : null;
			int len = Array.IndexOf(buf, (byte)0);
			if (len < 0) len = buf.Length;
			string text = Encoding.UTF8.GetString(buf, 0, len);
			onPiece?.Invoke(text);
			return text;
		}
	}

	/// <summary>最近一次 qf_generate 的返回码（&gt;0 生成字数，0 一个都没出，&lt;0 出错）。</summary>
	public static int LastErrorCode = 0;

	/// <summary>把错误码翻译成人话，界面直接显示，省得只会说「没有输出」。</summary>
	public static string LastErrorText()
	{
		switch (LastErrorCode)
		{
			case 0: return "模型没吐出任何 token（可能是这个模型的对话模板不匹配，或返回了结束符）";
			case -1: return "模型句柄无效（模型没加载成功）";
			case -2: return "提示词无法切分成 token（提示词太长或含异常字符）";
			case -3: return "推理上下文没建好（内存不足，换更小的模型试试）";
			case -4: return "模型解码失败（提示词超出上下文长度）";
			default: return "返回码 " + LastErrorCode;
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

	public static int LastErrorCode = 0;

	/// <summary>普通包里没有本地引擎，保留同名字段，便于共用调用代码。</summary>
	public static string LastError = "";


	public static string LastErrorText() => "本地推理引擎没有编进这个包（普通包），请装「本地引擎」版";

	public static string ModelPath() => "";

	public static Task<bool> EnsureLoadedAsync(int nCtx = 2048) => Task.FromResult(false);

	public static string Generate(string prompt, int maxTokens, Action<string> onPiece) => null;

	public static void Unload()
	{
	}
}

#endif
