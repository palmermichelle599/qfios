using System;
using System.IO;

namespace QFApp.Services;

/// <summary>
/// `.fan` 写入闸门（2026-12-12）。
///
/// 用户要求：**方案文件绝不能被程序自动改动**——只有用户在设计页显式保存时才允许写，
/// 计算过程一律只读。一旦算的过程中有代码试图写 .fan，说明哪里写错了，必须立刻暴露。
///
/// 用法：
///   · 计算入口 <c>XyFanRun</c> 用 <see cref="EnterCompute"/> 包起来；
///   · 所有写 .fan 的代码走 <see cref="Write"/>；
///   · 计算期间 <see cref="Write"/> 直接抛 <see cref="InvalidOperationException"/>（并在日志留痕）。
/// </summary>
public static class FanGuard
{
	private static readonly object Gate = new object();
	private static int _computeDepth;

	/// <summary>当前是否在方案计算中（计算期间禁止写 .fan）。</summary>
	public static bool InCompute
	{
		get { lock (Gate) { return _computeDepth > 0; } }
	}

	/// <summary>进入/退出计算区（可嵌套）。</summary>
	public static IDisposable EnterCompute(string what)
	{
		lock (Gate) { _computeDepth++; }
		return new Scope(delegate
		{
			lock (Gate) { if (_computeDepth > 0) _computeDepth--; }
		});
	}

	/// <summary>
	/// 写 .fan 的唯一入口。计算期间调用会抛异常（宁可报错，也不许悄悄改方案）。
	/// 用户在界面上主动保存/新建/删除步骤时不在计算区，正常写。
	/// </summary>
	public static void Write(string path, byte[] data)
	{
		if (string.IsNullOrEmpty(path)) throw new ArgumentException("写入路径为空", "path");
		if (data == null) throw new ArgumentNullException("data");
		lock (Gate)
		{
			if (_computeDepth > 0)
			{
				string msg = "计算过程中试图写入方案文件，已阻止：" + path;
				try { LogNote(msg); } catch { }
				throw new InvalidOperationException(msg);
			}
		}
		string dir = null;
		try { dir = Path.GetDirectoryName(path); } catch { }
		if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
		File.WriteAllBytes(path, data);
	}

	private static void LogNote(string msg)
	{
		try
		{
			string root = XyDirs.Root;
			if (string.IsNullOrEmpty(root)) return;
			string log = Path.Combine(root, "写方案被拦.log");
			File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n");
		}
		catch
		{
		}
	}

	private sealed class Scope : IDisposable
	{
		private Action _dispose;
		public Scope(Action dispose) { _dispose = dispose; }
		public void Dispose()
		{
			Action a = _dispose;
			_dispose = null;
			if (a != null) a();
		}
	}
}
