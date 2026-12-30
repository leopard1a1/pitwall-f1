namespace PitWall.Storage;

public sealed class DataDirectoryLayout(string root)
{
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    public string VersionFile => SafeNames.ResolveUnderRoot(Root, ".pitwall-version.json");
    public string LockFile => SafeNames.ResolveUnderRoot(Root, ".pitwall.lock");
    public string SettingsFile => SafeNames.ResolveUnderRoot(Root, "设置", "settings.json");
    public string ProfilesDirectory => SafeNames.ResolveUnderRoot(Root, "玩家档案");
    public string SessionsDirectory => SafeNames.ResolveUnderRoot(Root, "比赛记录");
    public string PerformanceDirectory => SafeNames.ResolveUnderRoot(Root, "车队与车辆性能");
    public string SetupsDirectory => SafeNames.ResolveUnderRoot(Root, "调教方案");
    public string SetupTestsDirectory => SafeNames.ResolveUnderRoot(Root, "调教测试记录");
    public string StrategiesDirectory => SafeNames.ResolveUnderRoot(Root, "比赛策略");
    public string PreparationsDirectory => SafeNames.ResolveUnderRoot(Root, "备战方案");
    public string RacePlansDirectory => SafeNames.ResolveUnderRoot(Root, "比赛计划");
    public string TrackRatesDirectory => SafeNames.ResolveUnderRoot(Root, "赛道与损耗倍率");
    public string ConversationsDirectory => SafeNames.ResolveUnderRoot(Root, "对话和汇报记录");
    public string LogsAndBackupsDirectory => SafeNames.ResolveUnderRoot(Root, "日志和备份");
    public string LogsDirectory => SafeNames.ResolveUnderRoot(Root, "日志和备份", "logs");
}

public enum DataFormatErrorKind
{
    CorruptMarker,
    NewerFormat,
    UnsupportedReaderRequirement,
    InvalidMarker,
}

public sealed class DataFormatException(DataFormatErrorKind kind, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public DataFormatErrorKind Kind { get; } = kind;
}
