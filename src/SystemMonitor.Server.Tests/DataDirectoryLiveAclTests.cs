using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace SystemMonitor.Server.Tests;

/// Живая проверка защиты каталога данных на настоящей файловой системе. Нужны права администратора (смена владельца):
/// без них тест выходит сразу и ничего не проверяет — это и есть единственный способ испытать ACL по-настоящему.
[Collection("acl-env")]   // ServerConfigTests на время работы ставят SM_SERVER_NO_ACL=1 — параллельно этот тест был бы пустым
public class DataDirectoryLiveAclTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sm-acl-" + Guid.NewGuid().ToString("N"));

    private static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static string Sid(IdentityReference r) => ((SecurityIdentifier)r).Value;

    [Fact]
    public void ProtectDirectoryReplacesPlantedAccessAndOwnership()
    {
        if (!IsElevated()) return;

        // что мог подготовить обычный пользователь до установки: явное «Users: полный доступ» на каталоге и файл внутри
        Directory.CreateDirectory(_dir);
        var di = new DirectoryInfo(_dir);
        var planted = di.GetAccessControl();
        planted.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
            FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        di.SetAccessControl(planted);
        var file = Path.Combine(_dir, "server.json");
        File.WriteAllText(file, "{}");

        ServerConfigStore.ProtectDirectory(_dir);

        var root = new DirectoryInfo(_dir).GetAccessControl();
        Assert.True(root.AreAccessRulesProtected);   // наследование от ProgramData/Temp отключено
        var rootSids = root.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(r => Sid(r.IdentityReference)).Distinct().OrderBy(s => s).ToList();
        Assert.Equal(new[] { "S-1-5-18", "S-1-5-32-544" }, rootSids);   // только SYSTEM и «Администраторы»
        Assert.Equal("S-1-5-32-544", Sid(root.GetOwner(typeof(SecurityIdentifier))!));

        // файл внутри тоже: владелец — администраторы, подложенных прав у Users нет
        var inner = new FileInfo(file).GetAccessControl();
        Assert.Equal("S-1-5-32-544", Sid(inner.GetOwner(typeof(SecurityIdentifier))!));
        var innerSids = inner.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(r => Sid(r.IdentityReference)).Distinct().OrderBy(s => s).ToList();
        Assert.Equal(new[] { "S-1-5-18", "S-1-5-32-544" }, innerSids);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* временный каталог */ }
    }
}
