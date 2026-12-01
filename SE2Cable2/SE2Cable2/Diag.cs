using System.Collections.Concurrent;
using SE2Core;

namespace SE2Cable2;

internal static class Diag
{
	private static readonly ConcurrentDictionary<string, byte> Seen = new ConcurrentDictionary<string, byte>();

	public static void Once(string key, string message)
	{
		if (Seen.TryAdd(key, 0))
		{
			Log.Write(message ?? "");
		}
	}
}
