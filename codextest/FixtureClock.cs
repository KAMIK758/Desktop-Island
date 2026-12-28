// SPDX-License-Identifier: GPL-3.0-only
// These helpers are used only for the synthetic JSONL file in the test directory.
// Several Windows filesystems can assign identical timestamps to rapid writes
// of equal length. Each fixture represents a distinct event, even on those hosts.
internal static class FixtureClock
{
    private static readonly DateTime Origin = DateTime.UtcNow.AddHours(-1);
    private static int sequence;

    private static void Advance(string path)
    {
        var expected = Origin.AddSeconds(2 * Interlocked.Increment(ref sequence));
        File.SetLastWriteTimeUtc(path, expected);
    }

    public static void WriteAllText(string path, string content)
    {
        File.WriteAllText(path, content);
        Advance(path);
    }

    public static void AppendAllText(string path, string content)
    {
        File.AppendAllText(path, content);
        Advance(path);
    }
}