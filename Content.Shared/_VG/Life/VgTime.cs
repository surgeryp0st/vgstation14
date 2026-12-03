namespace Content.Shared._VG.Life;

public static class VgTime
{
    /// <summary>
    ///     vg13 worldtime2text(): the station clock, which reads 12:00 when the round starts.
    /// </summary>
    public static string WorldTimeText(TimeSpan roundTime, bool seconds = false)
    {
        if (roundTime < TimeSpan.Zero)
            roundTime = TimeSpan.Zero;

        var hours = ((int) roundTime.TotalHours + 12) % 24;
        var text = $"{hours:00}:{roundTime.Minutes:00}";
        return seconds ? $"{text}:{roundTime.Seconds:00}" : text;
    }
}
