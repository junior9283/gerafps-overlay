# Testes — GeraFPS

## Suíte

| O quê | Comando | Tempo |
|---|---|---|
| Unitários (FPS/1% low, formatação, configurações, atalho) | `dotnet test tests/GeraFps.Tests` | < 1 s |
| Build + MSI | `.\build.ps1 -Version x.y.z` | ~1 min |
| Validação manual do FPS (elevado) | `powershell -STA -File tools\demo-scene.ps1` com o app aberto: deve marcar a taxa do monitor (ex.: 60) | 1 min |
| Prints do README (elevado) | `.\tools\capture-screenshots.ps1 -Exe artifacts\publish\GeraFPS.exe` | 1 min |

O projeto de testes compila só os arquivos de lógica pura de `src/GeraFps/Core` (linkados), já que o app é um executável self-contained.
ETW, sensores e instalador exigem administrador e são validados manualmente (tabela acima e instalação/desinstalação silenciosa do MSI).

## Armadilhas conhecidas

- **ETW e sensores de CPU exigem administrador**: sem elevação, o FPS e a temperatura da CPU não aparecem.
- **PowerShell 5.1** lê `.ps1` sem BOM como ANSI: salve scripts com acentos em UTF-8 **com BOM**.
- No PowerShell, `$null` passado para parâmetro `string` de P/Invoke vira `""`: use `[NullString]::Value` (ex.: `FindWindow`).
- `CopyFromScreen` do .NET Framework rejeita `SourceCopy -bor CaptureBlt`; use só `SourceCopy` (o DWM já compõe janelas em camadas).
- WiX 7 exige aceitar o EULA da OSMF; o projeto usa WiX 5.0.2 (MS-RL), que não exige.

## Registro de bugs

| Sintoma | Causa | Correção | Teste | Lição |
|---|---|---|---|---|
| Ao iniciar, o app tirava o jogo do primeiro plano e o FPS ficava `--` | A janela message-only do atalho global (`HwndSource`) herdava o direito de foco concedido ao processo recém-iniciado | `ExtendedWindowStyle = WS_EX_NOACTIVATE` (+ `WindowStyle = 0`) no `HwndSource` do atalho; o loop também ignora o próprio processo e mantém o último jogo medido | `HotkeyTests.Hotkey_window_is_message_only_and_invisible` + validação com a cena demo | Toda janela auxiliar de um overlay precisa de `NOACTIVATE`, até as invisíveis/message-only |
