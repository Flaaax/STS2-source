using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MegaCrit.Sts2.Core.Logging;

namespace MegaCrit.Sts2.Core.Debug;

/// <summary>
/// The crash signal handlers and alternate signal stack that were in place before Sentry's native layer started,
/// so they can be put back after it closes. Linux only.
///
/// Closing sentry-native's crashpad backend sets every crash signal to SIG_DFL instead of restoring the previous
/// handler, and disables the closing thread's alternate signal stack (crashpad_backend_shutdown, sentry-native
/// 0.15.3). That drops the .NET runtime's SIGSEGV handler, which is what turns a null dereference in managed code
/// into a NullReferenceException, so after the close a null dereference kills the game. Windows and macOS don't
/// go through this path: the reset is Linux-only in that function, and macOS uses sentry-cocoa.
///
/// struct sigaction and stack_t are kept as opaque buffers and copied back unchanged, so their layout only matters
/// for the two fields read here: the handler pointer that leads struct sigaction, and ss_flags right after the
/// ss_sp pointer in stack_t. Both sit there on every glibc target the game ships on.
/// </summary>
internal sealed class CrashSignalHandlers
{
	private static readonly (int Number, string Name)[] _signals = new(int, string)[10]
	{
		(3, "SIGQUIT"),
		(4, "SIGILL"),
		(5, "SIGTRAP"),
		(6, "SIGABRT"),
		(7, "SIGBUS"),
		(8, "SIGFPE"),
		(11, "SIGSEGV"),
		(24, "SIGXCPU"),
		(25, "SIGXFSZ"),
		(31, "SIGSYS")
	};

	private const int _bufferSize = 256;

	private const nint _sigDfl = 0;

	private const int _ssDisable = 2;

	private readonly Dictionary<int, byte[]> _actions;

	private readonly byte[]? _altStack;

	private readonly int _threadId;

	private CrashSignalHandlers(Dictionary<int, byte[]> actions, byte[]? altStack, int threadId)
	{
		_actions = actions;
		_altStack = altStack;
		_threadId = threadId;
	}

	/// <summary>
	/// Records the current crash signal handlers and this thread's alternate signal stack. Call right before
	/// Sentry's native layer starts, on the thread that starts it. Returns null off Linux.
	/// </summary>
	public static CrashSignalHandlers? Capture()
	{
		if (!OperatingSystem.IsLinux())
		{
			return null;
		}
		Dictionary<int, byte[]> dictionary = new Dictionary<int, byte[]>();
		(int, string)[] signals = _signals;
		for (int i = 0; i < signals.Length; i++)
		{
			(int, string) tuple = signals[i];
			int item = tuple.Item1;
			string item2 = tuple.Item2;
			byte[] array = new byte[256];
			if (TryGetAction(item, array))
			{
				dictionary[item] = array;
				continue;
			}
			Log.Warn($"[Sentry.NET] Could not read the {item2} handler (errno {Marshal.GetLastPInvokeError()})");
		}
		byte[] array2 = new byte[256];
		if (!TryGetAltStack(array2))
		{
			Log.Warn($"[Sentry.NET] Could not read the alternate signal stack (errno {Marshal.GetLastPInvokeError()})");
			array2 = null;
		}
		return new CrashSignalHandlers(dictionary, array2, Environment.CurrentManagedThreadId);
	}

	/// <summary>
	/// Puts back each recorded handler that has since been reset to SIG_DFL, and the alternate signal stack if it
	/// has since been disabled. Call after Sentry's native layer closes. Anything someone else has installed in
	/// the meantime is left alone.
	/// </summary>
	public void RestoreWhereReset()
	{
		List<string> list = new List<string>();
		(int, string)[] signals = _signals;
		for (int i = 0; i < signals.Length; i++)
		{
			var (num, text) = signals[i];
			if (!_actions.TryGetValue(num, out byte[] value) || HandlerOf(value) == 0)
			{
				continue;
			}
			byte[] array = new byte[256];
			if (TryGetAction(num, array) && HandlerOf(array) == 0)
			{
				if (TrySetAction(num, value))
				{
					list.Add(text);
					continue;
				}
				Log.Warn($"[Sentry.NET] Could not restore the {text} handler (errno {Marshal.GetLastPInvokeError()})");
			}
		}
		if (RestoreAltStackIfDisabled())
		{
			list.Add("alternate signal stack");
		}
		if (list.Count > 0)
		{
			Log.Info("[Sentry.NET] Restored what closing Sentry reset: " + string.Join(", ", list));
		}
	}

	private bool RestoreAltStackIfDisabled()
	{
		if (_altStack == null || IsDisabled(_altStack))
		{
			return false;
		}
		if (Environment.CurrentManagedThreadId != _threadId)
		{
			Log.Warn("[Sentry.NET] Sentry closed on a different thread than it started on; alternate signal stack not restored");
			return false;
		}
		byte[] array = new byte[256];
		if (!TryGetAltStack(array) || !IsDisabled(array))
		{
			return false;
		}
		if (TrySetAltStack(_altStack))
		{
			return true;
		}
		Log.Warn($"[Sentry.NET] Could not restore the alternate signal stack (errno {Marshal.GetLastPInvokeError()})");
		return false;
	}

	private static nint HandlerOf(byte[] action)
	{
		return MemoryMarshal.Read<nint>((ReadOnlySpan<byte>)action);
	}

	private static bool IsDisabled(byte[] stack)
	{
		return (MemoryMarshal.Read<int>(stack.AsSpan(IntPtr.Size)) & 2) != 0;
	}

	private unsafe static bool TryGetAction(int signal, byte[] into)
	{
		fixed (byte* oldAction = into)
		{
			return SigAction(signal, null, oldAction) == 0;
		}
	}

	private unsafe static bool TrySetAction(int signal, byte[] action)
	{
		fixed (byte* action2 = action)
		{
			return SigAction(signal, action2, null) == 0;
		}
	}

	private unsafe static bool TryGetAltStack(byte[] into)
	{
		fixed (byte* oldStack = into)
		{
			return SigAltStack(null, oldStack) == 0;
		}
	}

	private unsafe static bool TrySetAltStack(byte[] stack)
	{
		fixed (byte* stack2 = stack)
		{
			return SigAltStack(stack2, null) == 0;
		}
	}

	[LibraryImport("libc", EntryPoint = "sigaction", SetLastError = true)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "9.0.12.31616")]
	[SkipLocalsInit]
	private unsafe static int SigAction(int signal, byte* action, byte* oldAction)
	{
		Marshal.SetLastSystemError(0);
		int result = __PInvoke(signal, action, oldAction);
		int lastSystemError = Marshal.GetLastSystemError();
		Marshal.SetLastPInvokeError(lastSystemError);
		return result;
		[DllImport("libc", EntryPoint = "sigaction", ExactSpelling = true)]
		static extern unsafe int __PInvoke(int __signal_native, byte* __action_native, byte* __oldAction_native);
	}

	[LibraryImport("libc", EntryPoint = "sigaltstack", SetLastError = true)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "9.0.12.31616")]
	[SkipLocalsInit]
	private unsafe static int SigAltStack(byte* stack, byte* oldStack)
	{
		Marshal.SetLastSystemError(0);
		int result = __PInvoke(stack, oldStack);
		int lastSystemError = Marshal.GetLastSystemError();
		Marshal.SetLastPInvokeError(lastSystemError);
		return result;
		[DllImport("libc", EntryPoint = "sigaltstack", ExactSpelling = true)]
		static extern unsafe int __PInvoke(byte* __stack_native, byte* __oldStack_native);
	}
}
