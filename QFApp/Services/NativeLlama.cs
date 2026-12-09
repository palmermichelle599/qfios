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
///
/// 防护原则（AI 页闪退修复）：
/// 1) 不再拿 qf_context_size(IntPtr.Zero) 去「探测」引擎在不在——把 0 当句柄送进原生代码，
///    原生端只要没判空就是 EXC_BAD_ACCESS，iOS 直接把进程杀掉，托管 try/catch 抓不到。
///    「有没有编进来」看编译期常量 QF_LOCAL_ENGINE 就够了，这是纯托管判断，零风险。
/// 2) 所有 DllImport 调用都包 try/catch，把 DllNotFound/EntryPointNotFound 之类变成 LastError 文本。
/// 3) 任何属性都不做 IO 之外的副作用；模型文件路径找不到时返回空串而不是抛。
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

	/// <summary>最近一次成功加载后的上下文长度（诊断用，0 表示没取到）。</summary>
	public static int LastContextSize = 0;

	/// <summary>
	/// 引擎是否编进本包。只看编译期常量：定义了 QF_LOCAL_ENGINE 就说明 qf_* 符号已静态链入。
	/// 绝不调用原生函数探测（见类注释第 1 条），所以它在页面上随便调都安全。
	/// </summary>
	public static bool EngineLinked
	{
		get
		{
			try
			{
				return true;
			}
			catch
			{
				return false;
			}
		}
	}

	/// <summary>模型文件路径；找不到就返回空串（不抛）。</summary>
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

	/// <summary>引擎已编入 + models 目录里有 >20MB 的 .gguf。纯托管判断，不碰原生。</summary>
	public static bool IsAvailable
	{
		get
		{
			try
			{
				return EngineLinked && ModelPath().Length > 0;
			}
			catch (Exception ex)
			{
				LastError = "检查本地模型可用性失败：" + ex.Message;
				return false;
			}
		}
	}

	public static Task<bool> EnsureLoadedAsync(int nCtx = 2048)
	{
		return Task.Run(() =>
		{
			try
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
				if (path.Length == 0)
				{
					LastError = "没有可用模型：models 目录里没有 >20MB 的 .gguf（去「📦 模型」下载或导入）";
					return false;
				}
				lock (Gate)
				{
					if (_handle != IntPtr.Zero && _loadedPath == path) return true;
					if (_handle != IntPtr.Zero)
					{
						try { Free(_handle); } catch (Exception ex) { LastError = "释放旧句柄失败（已忽略）：" + ex.Message; }
						_handle = IntPtr.Zero;
					}
					IntPtr h = IntPtr.Zero;
					try
					{
						h = Load(path, nCtx, Math.Max(2, Environment.ProcessorCount - 1));
					}
					catch (Exception ex)
					{
						// DllNotFoundException / EntryPointNotFoundException / MarshalDirectiveException…
						// 都转成文字，别让它往上冒到 async void 里杀进程
						LastError = "调用 qf_load 失败：" + ex.GetType().Name + " " + ex.Message;
						_handle = IntPtr.Zero;
						_loadedPath = "";
						return false;
					}
					_handle = h;
					_loadedPath = path;
					if (_handle == IntPtr.Zero)
					{
						LastError = "qf_load 返回空句柄（模型文件损坏 / 格式不支持 / 内存不足）";
						return false;
					}
					try { LastContextSize = QfContextSize(_handle); } catch { LastContextSize = 0; }
					LastError = "";
					return true;
				}
			}
			catch (Exception ex)
			{
				LastError = "加载本地模型出错：" + ex.GetType().Name + " " + ex.Message;
				return false;
			}
		});
	}

	public static string Generate(string prompt, int maxTokens, Action<string> onPiece)
	{
		try
		{
			lock (Gate)
			{
				if (_handle == IntPtr.Zero)
				{
					LastErrorCode = -1;
					LastError = "模型句柄无效（模型没加载成功）";
					return null;
				}
				if (prompt == null) prompt = "";
				byte[] buf = new byte[64 * 1024];
				int n;
				try
				{
					n = QfGenerate(_handle, prompt, maxTokens, buf, buf.Length, IntPtr.Zero, IntPtr.Zero);
				}
				catch (Exception ex)
				{
					LastErrorCode = -5;
					LastError = "调用 qf_generate 失败：" + ex.GetType().Name + " " + ex.Message;
					return null;
				}
				LastErrorCode = n;
				if (n <= 0)
				{
					if (n < 0) LastError = LastErrorText();
					return n == 0 ? "" : null;
				}
				int len = Array.IndexOf(buf, (byte)0);
				if (len < 0) len = buf.Length;
				if (len > buf.Length) len = buf.Length;
				string text = Encoding.UTF8.GetString(buf, 0, len);
				onPiece?.Invoke(text);
				return text;
			}
		}
		catch (Exception ex)
		{
			LastErrorCode = -5;
			LastError = "生成本地回复出错：" + ex.GetType().Name + " " + ex.Message;
			return null;
		}
	}

	/// <summary>最近一次 qf_generate 的返回码（&gt;0 生成字数，0 一个都没出，&lt;0 出错，-5 托管侧异常）。</summary>
	public static int LastErrorCode = 0;

	/// <summary>把错误码翻译成人话，界面直接显示，省得只会说「没有输出」。</summary>
	public static string LastErrorText()
	{
		try
		{
			if (!string.IsNullOrEmpty(LastError) && LastErrorCode < 0) return LastError + "（返回码 " + LastErrorCode + "）";
			switch (LastErrorCode)
			{
				case 0: return "模型没吐出任何 token（可能是这个模型的对话模板不匹配，或返回了结束符）";
				case -1: return "模型句柄无效（模型没加载成功）";
				case -2: return "提示词无法切分成 token（提示词太长或含异常字符）";
				case -3: return "推理上下文没建好（内存不足，换更小的模型试试）";
				case -4: return "模型解码失败（提示词超出上下文长度）";
				case -5: return string.IsNullOrEmpty(LastError) ? "本地推理调用异常（详见 XY\\崩溃日志.txt）" : LastError;
				default: return "返回码 " + LastErrorCode;
			}
		}
		catch
		{
			return "本地推理状态未知";
		}
	}

	public static void Unload()
	{
		try
		{
			lock (Gate)
			{
				if (_handle != IntPtr.Zero)
				{
					try { Free(_handle); } catch { }
					_handle = IntPtr.Zero;
					_loadedPath = "";
				}
			}
		}
		catch
		{
		}
	}
}

#else

/// <summary>
/// 常规构建的占位实现：没有链接本地推理库，一切返回「不可用」，
/// 上层自动回落到「资料检索 + 联网 API」。
/// 注意：这里的方法一律不碰原生、不抛异常——AI 页可以放心地在构造/OnAppearing 里调用。
/// </summary>
public static class NativeLlama
{
	public static bool EngineLinked => false;

	public static bool IsAvailable => false;

	public static int LastErrorCode = 0;

	public static int LastContextSize = 0;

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
