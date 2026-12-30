using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using PitWall.Core;
using PitWall.Storage;

namespace PitWall.Ai;

public interface ISecretProtector
{
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] protectedBytes);
}

public sealed class AiSecretUnavailableException(string message, Exception? inner = null)
    : Exception(message, inner);

/// <summary>Windows DPAPI for the current user. Protected bytes never leave the local data directory.</summary>
public sealed class DpapiSecretProtector : ISecretProtector
{
    private const int UiForbidden = 0x1;

    public byte[] Protect(byte[] plaintext)
    {
        return Transform(plaintext, protect: true);
    }

    public byte[] Unprotect(byte[] protectedBytes)
    {
        return Transform(protectedBytes, protect: false);
    }

    private static byte[] Transform(byte[] input, bool protect)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DPAPI 仅在 Windows 上可用。");
        }

        var inputBlob = Allocate(input);
        var output = new DataBlob();
        try
        {
            var success = protect
                ? CryptProtectData(ref inputBlob, "PitWall AI key", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output)
                : CryptUnprotectData(ref inputBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            if (!success)
            {
                throw new AiSecretUnavailableException(
                    "AI 密钥无法使用当前 Windows 用户的 DPAPI 解密，请重新填写。",
                    new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            }

            var bytes = new byte[output.Size];
            Marshal.Copy(output.Data, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            Marshal.FreeHGlobal(inputBlob.Data);
            if (output.Data != IntPtr.Zero)
            {
                LocalFree(output.Data);
            }
        }
    }

    private static DataBlob Allocate(byte[] bytes)
    {
        var pointer = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, pointer, bytes.Length);
        return new DataBlob { Size = bytes.Length, Data = pointer };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

public sealed class AiConfigurationStore(DataDirectoryLayout layout, AtomicFileWriter writer, ISecretProtector protector)
{
    private readonly JsonFileStore _files = new(writer);
    private readonly ISecretProtector _protector = protector;
    private readonly DataDirectoryLayout _layout = layout;

    public AiModelConfig Load()
    {
        var path = ConfigPath;
        var config = File.Exists(path)
            ? _files.Read<AiModelConfig>(path)
            : new AiModelConfig();
        AiModelConfigValidator.ThrowIfInvalid(config);
        return config;
    }

    public void Save(AiModelConfig config)
    {
        AiModelConfigValidator.ThrowIfInvalid(config);
        _files.Write(ConfigPath, config);
    }

    public bool HasSecret => File.Exists(SecretPath);

    public void SaveSecret(string secret)
    {
        var protectedBytes = _protector.Protect(Encoding.UTF8.GetBytes(secret));
        writer.Write(SecretPath, protectedBytes);
    }

    public string? ReadSecret()
    {
        if (!HasSecret)
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(SecretPath)));
        }
        catch (AiSecretUnavailableException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new AiSecretUnavailableException("AI 密钥文件无法读取或解密，请重新填写。", exception);
        }
    }

    public void ClearSecret()
    {
        if (File.Exists(SecretPath))
        {
            File.Delete(SecretPath);
        }
    }

    private string ConfigPath => SafeNames.ResolveUnderRoot(_layout.Root, "设置", "ai.json");

    private string SecretPath => SafeNames.ResolveUnderRoot(_layout.Root, "设置", "ai-secret.dpapi");
}
