using System.Security.AccessControl;
using System.Security.Principal;

namespace GeraFps.Core;

/// <summary>
/// Pasta temporária gravável só por Administradores e SYSTEM. O app roda elevado: arquivos que ele
/// executa ou importa (instalador do PawnIO, XML da tarefa agendada) não podem ficar onde um processo
/// comum do mesmo usuário consiga trocá-los.
/// </summary>
public sealed class SecureTemp : IDisposable
{
    private readonly string _dir;

    public SecureTemp()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        // C:\Windows\Temp: usuários comuns criam itens ali, mas não renomeiam/apagam os de outros
        // (no %TEMP% do usuário dava para trocar a pasta inteira por outra com o mesmo nome).
        _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"GeraFPS_{Guid.NewGuid():N}");
        new DirectoryInfo(_dir).Create(security);
    }

    public string File(string name) => Path.Combine(_dir, name);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
