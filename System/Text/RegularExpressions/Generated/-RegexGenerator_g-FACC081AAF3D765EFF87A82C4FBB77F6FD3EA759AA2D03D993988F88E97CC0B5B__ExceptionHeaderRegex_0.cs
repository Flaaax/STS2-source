using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "9.0.12.31616")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__ExceptionHeaderRegex_0 : Regex
{
	private sealed class RunnerFactory : RegexRunnerFactory
	{
		private sealed class Runner : RegexRunner
		{
			protected override void Scan(ReadOnlySpan<char> inputSpan)
			{
				if (TryFindNextPossibleStartingPosition(inputSpan) && !TryMatchAtCurrentPosition(inputSpan))
				{
					runtextpos = inputSpan.Length;
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				if (num <= inputSpan.Length - 9 && num == 0)
				{
					return true;
				}
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				int start = num;
				int num2 = 0;
				int num3 = 0;
				int num4 = 0;
				int num5 = 0;
				int num6 = 0;
				int num7 = 0;
				int num8 = 0;
				int pos = 0;
				ReadOnlySpan<char> span = inputSpan.Slice(num);
				if (num != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				num4 = num;
				int i;
				for (i = 0; (uint)i < (uint)span.Length && char.IsWhiteSpace(span[i]); i++)
				{
				}
				span = span.Slice(i);
				num += i;
				num5 = num;
				while (true)
				{
					num2 = Crawlpos();
					num8 = 0;
					while (true)
					{
						_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.StackPush(ref runstack, ref pos, Crawlpos(), num);
						num8++;
						int start2 = num;
						ulong num9;
						if (span.IsEmpty || (long)((ulong)(-261993005120L << (int)(num9 = (uint)(span[0] - 65))) & (num9 - 64)) >= 0L)
						{
							break;
						}
						int num10 = span.Slice(1).IndexOfAnyExcept(_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.s_asciiWordChars);
						if (num10 < 0)
						{
							num10 = span.Length - 1;
						}
						span = span.Slice(num10);
						num += num10;
						if ((uint)span.Length < 2u || span[1] != '.')
						{
							break;
						}
						num += 2;
						span = inputSpan.Slice(num);
						Capture(1, start2, num);
					}
					while (--num8 >= 0)
					{
						num = runstack[--pos];
						UncaptureUntil(runstack[--pos]);
						span = inputSpan.Slice(num);
						num6 = num;
						int num11 = span.IndexOfAnyExcept(_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.s_asciiWordChars);
						if (num11 < 0)
						{
							num11 = span.Length;
						}
						span = span.Slice(num11);
						num += num11;
						num7 = num;
						while (true)
						{
							num3 = Crawlpos();
							if (!span.StartsWith("Exception") || !_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.IsBoundary(inputSpan, num + 9))
							{
								UncaptureUntil(num3);
								if (_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.s_hasTimeout)
								{
									CheckTimeout();
								}
								if (num6 >= num7 || (num7 = inputSpan.Slice(num6, Math.Min(inputSpan.Length, num7 + 8) - num6).LastIndexOf("Exception")) < 0)
								{
									break;
								}
								num7 += num6;
								num = num7;
								span = inputSpan.Slice(num);
								continue;
							}
							Capture(0, start, runtextpos = num + 9);
							return true;
						}
					}
					UncaptureUntil(num2);
					if (_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (num4 >= num5)
					{
						break;
					}
					num = --num5;
					span = inputSpan.Slice(num);
				}
				UncaptureUntil(0);
				return false;
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				void UncaptureUntil(int capturePosition)
				{
					while (Crawlpos() > capturePosition)
					{
						Uncapture();
					}
				}
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__ExceptionHeaderRegex_0 Instance = new _003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__ExceptionHeaderRegex_0();

	private _003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__ExceptionHeaderRegex_0()
	{
		pattern = "\\A\\s*([A-Za-z_][A-Za-z0-9_]*\\.)*[A-Za-z0-9_]*Exception\\b";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFACC081AAF3D765EFF87A82C4FBB77F6FD3EA759AA2D03D993988F88E97CC0B5B__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 2;
	}
}
