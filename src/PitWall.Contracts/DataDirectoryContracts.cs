namespace PitWall.Contracts;

public sealed record DataDirectoryUsageDto(
    string Name,
    long Bytes,
    int Files);

public sealed record DataDirectoryInfoDto(
    string DataRoot,
    long TotalBytes,
    int TotalFiles,
    IReadOnlyList<DataDirectoryUsageDto> Directories,
    IReadOnlyList<string> Diagnostics,
    DateTimeOffset GeneratedAt);

public sealed record OpenDataDirectoryResultDto(bool Accepted, string DataRoot);
