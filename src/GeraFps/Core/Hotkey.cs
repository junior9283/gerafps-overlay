using System.Windows.Input;
using System.Windows.Interop;

namespace GeraFps.Core;

/// <summary>Atalho global (ex.: "Ctrl+Shift+F12") registrado numa janela só de mensagens.</summary>
public sealed class Hotkey : IDisposable
{
    private const int Id = 0x4750;
    private static readonly ModifierKeysConverter ModifiersConverter = new();
    // Janela só de mensagens (HWND_MESSAGE) e sem ativação: sem NOACTIVATE ela herdava o foco
    // concedido ao processo recém-iniciado e tirava o jogo do primeiro plano.
    private readonly HwndSource _source = new(new HwndSourceParameters("GeraFPS.Hotkey")
    {
        ParentWindow = new IntPtr(-3), WindowStyle = 0, ExtendedWindowStyle = Native.WS_EX_NOACTIVATE,
    });
    private bool _registered;

    public event Action? Pressed;

    public Hotkey() => _source.AddHook(WndProc);

    internal IntPtr Handle => _source.Handle;

    /// <summary>"Mods+Tecla": a última parte é a tecla, o resto os modificadores (Ctrl, Alt, Shift, Win).</summary>
    public static bool TryParse(string? text, out ModifierKeys modifiers, out Key key)
    {
        modifiers = ModifierKeys.None;
        key = Key.None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        int split = text.LastIndexOf('+');
        var keyText = text[(split + 1)..].Trim();
        if (int.TryParse(keyText, out _) || !Enum.TryParse(keyText, true, out key) || key == Key.None) return false;
        if (split < 0) return true;
        try
        {
            modifiers = (ModifierKeys)ModifiersConverter.ConvertFromInvariantString(text[..split])!;
            return true;
        }
        catch (NotSupportedException)
        {
            key = Key.None;
            return false;
        }
    }

    public static string Format(ModifierKeys modifiers, Key key) =>
        modifiers == ModifierKeys.None ? key.ToString() : $"{ModifiersConverter.ConvertToInvariantString(modifiers)}+{key}";

    /// <summary>Registra o atalho; retorna falso se for inválido ou já estiver em uso por outro app.</summary>
    public bool Register(string text)
    {
        Unregister();
        if (!TryParse(text, out var mods, out var key)) return false;
        // Os valores de ModifierKeys coincidem com os MOD_* do RegisterHotKey.
        _registered = Native.RegisterHotKey(_source.Handle, Id, (uint)mods | Native.MOD_NOREPEAT, (uint)KeyInterop.VirtualKeyFromKey(key));
        return _registered;
    }

    private void Unregister()
    {
        if (_registered) Native.UnregisterHotKey(_source.Handle, Id);
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && wParam.ToInt32() == Id)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }
}
