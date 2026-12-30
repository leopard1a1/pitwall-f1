using System.Security.Cryptography;
using System.Text;

namespace PitWall.Storage;

public static class SafeNames
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly HashSet<char> InvalidCharacters = new(
        Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']));

    public static string SanitizeSegment(string? original, int maxLength = 80)
    {
        if (maxLength < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLength));
        }

        var normalized = (original ?? string.Empty).Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (char.IsControl(character) || InvalidCharacters.Contains(character))
            {
                builder.Append('_');
            }
            else
            {
                builder.Append(character);
            }
        }

        var value = builder.ToString().Trim().TrimEnd('.', ' ');
        if (value.Length == 0)
        {
            value = "未命名";
        }

        if (IsReservedDeviceName(value))
        {
            value = "_" + value;
        }

        if (value.Length > maxLength)
        {
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..8];
            value = value[..(maxLength - 9)].TrimEnd('.', ' ') + "~" + digest;
        }

        return value.TrimEnd('.', ' ');
    }

    public static string EnsureUniqueDirectoryName(string desired, IEnumerable<string> existingNames)
    {
        var candidate = SanitizeSegment(desired);
        var existing = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(candidate))
        {
            return candidate;
        }

        for (var suffix = 2; suffix < int.MaxValue; suffix++)
        {
            var next = $"{candidate}_{suffix}";
            if (!existing.Contains(next))
            {
                return next;
            }
        }

        throw new InvalidOperationException("无法生成唯一目录名。");
    }

    public static string ResolveUnderRoot(string root, params string[] segments)
    {
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var current = rootFull;
        foreach (var segment in segments)
        {
            if (string.IsNullOrEmpty(segment) ||
                segment is "." or ".." ||
                segment.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0 ||
                Path.IsPathRooted(segment))
            {
                throw new ArgumentException("路径段必须是单个相对名称。", nameof(segments));
            }

            current = Path.Combine(current, segment);
        }

        var full = Path.GetFullPath(current);
        if (!full.Equals(rootFull, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("路径越出数据根目录。");
        }

        return full;
    }

    public static string CreateUniqueDirectory(string parent, string desiredName)
    {
        Directory.CreateDirectory(parent);
        var existing = Directory.EnumerateDirectories(parent)
            .Select(path => Path.GetFileName(path))
            .Where(name => name is not null)
            .Cast<string>();
        var name = EnsureUniqueDirectoryName(desiredName, existing);
        var path = ResolveUnderRoot(parent, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static bool IsReservedDeviceName(string value)
    {
        var baseName = value.Split('.', 2)[0].TrimEnd(' ', '.');
        return ReservedDeviceNames.Contains(baseName);
    }
}

