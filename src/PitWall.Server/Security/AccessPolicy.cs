using System.Net;
using PitWall.Contracts;

namespace PitWall.Server.Security;

public enum Capability
{
    ViewData,
    WriteNonDestructive,
    ConfirmDisclaimer,
    ExitApplication,
    ManageSettings,
    ManageConnection,
    ManageAiConfiguration,
    UseVoice,
    DeleteSessions,
    ClearDriverProfile,
    OpenDataDirectory,
    ReadHostSystemInfo,
    ViewAiRecords,
    ManageRates,
    DeleteGarageVersions,
    ManageSetupTests,
}

public interface IAccessPolicy
{
    bool IsHost(HttpContext context);
    bool IsAllowed(Capability capability, bool isHost);
}

public sealed class AccessPolicy : IAccessPolicy
{
    public bool IsHost(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var address = context.Connection.RemoteIpAddress;
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return IPAddress.IsLoopback(address);
    }

    public bool IsAllowed(Capability capability, bool isHost) => capability switch
    {
        Capability.ViewData => true,
        Capability.WriteNonDestructive => true,
        Capability.ConfirmDisclaimer => isHost,
        Capability.ExitApplication => isHost,
        Capability.ManageSettings => isHost,
        Capability.ManageConnection => isHost,
        Capability.ManageAiConfiguration => isHost,
        Capability.UseVoice => isHost,
        Capability.DeleteSessions => isHost,
        Capability.ClearDriverProfile => isHost,
        Capability.OpenDataDirectory => isHost,
        Capability.ReadHostSystemInfo => isHost,
        Capability.ViewAiRecords => isHost,
        Capability.ManageRates => isHost,
        Capability.DeleteGarageVersions => isHost,
        Capability.ManageSetupTests => isHost,
        _ => false,
    };
}

public static class CapabilityNames
{
    public static string For(Capability capability) => capability switch
    {
        Capability.ViewData => "查看数据",
        Capability.WriteNonDestructive => "保存方案",
        Capability.ConfirmDisclaimer => "确认免责声明",
        Capability.ExitApplication => "退出程序",
        Capability.ManageSettings => "修改主机设置",
        Capability.ManageConnection => "修改连接",
        Capability.ManageAiConfiguration => "配置 AI",
        Capability.UseVoice => "使用语音",
        Capability.DeleteSessions => "删除比赛",
        Capability.ClearDriverProfile => "清空画像",
        Capability.OpenDataDirectory => "打开数据目录",
        Capability.ReadHostSystemInfo => "查看主机信息",
        Capability.ViewAiRecords => "查看对话和提案记录",
        Capability.ManageRates => "管理损耗倍率",
        Capability.DeleteGarageVersions => "删除车库版本",
        Capability.ManageSetupTests => "管理调教测试记录",
        _ => "执行此操作",
    };
}
