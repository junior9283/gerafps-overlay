# Testes — GeraFPS

## Suíte

| O quê | Comando | Tempo |
|---|---|---|
| Unitários (FPS/1% low, formatação, configurações, atalho) | `dotnet test tests/GeraFps.Tests` | < 1 s |
| Build + MSI | `.\build.ps1 -Version x.y.z` | ~1 min |
| Validação manual do FPS (elevado) | `powershell -STA -File tools\demo-scene.ps1` com o app aberto: deve marcar a taxa do monitor (ex.: 60) | 1 min |
| Validação manual de frame generation (elevado) | `powershell -STA -File tools\demo-scene.ps1 -FrameGen` com "FPS reais" e "FPS gerados" ligados: a 60 Hz deve marcar ~`Real 30  Ger 30` (a cena marca 1 de cada 2 frames como FSR FG no provedor Intel-PresentMon). Com `-ReflexFrameGen` (marcadores Reflex só em 1 de cada 2 frames, como DLSS FG): ~`Real ~30  Ger ~30` | 1 min |
| Prints do README (elevado) | `.\tools\capture-screenshots.ps1 -Exe artifacts\publish\GeraFPS.exe` | 1 min |

O projeto de testes compila só os arquivos de lógica pura de `src/GeraFps/Core` (linkados), já que o app é um executável self-contained.
ETW, sensores e instalador exigem administrador e são validados manualmente (tabela acima e instalação/desinstalação silenciosa do MSI).

## Armadilhas conhecidas

- **ETW e sensores de CPU exigem administrador**: sem elevação, o FPS e a temperatura da CPU não aparecem.
- **PowerShell 5.1** lê `.ps1` sem BOM como ANSI: salve scripts com acentos em UTF-8 **com BOM**.
- No PowerShell, `$null` passado para parâmetro `string` de P/Invoke vira `""`: use `[NullString]::Value` (ex.: `FindWindow`).
- `CopyFromScreen` do .NET Framework rejeita `SourceCopy -bor CaptureBlt`; use só `SourceCopy` (o DWM já compõe janelas em camadas).
- **Frame generation:** o evento `PresentFrameType` (Intel-PresentMon) tem payload empacotado (FrameId uint32 + FrameType uint8, offset 4) e não há manifesto registrado no sistema: é lido em bytes. Os marcadores Reflex (PCL) são TraceLogging, sem ID fixo: são lidos pelo parser dinâmico pelo nome (`PCLStatsEvent`/`ReflexStatsEvent`, campo `Marker`). DLSS FG sem marcadores Reflex não é detectado.
- WiX 7 exige aceitar o EULA da OSMF; o projeto usa WiX 5.0.2 (MS-RL), que não exige.

## Registro de bugs

| Sintoma | Causa | Correção | Teste | Lição |
|---|---|---|---|---|
| Ao iniciar, o app tirava o jogo do primeiro plano e o FPS ficava `--` | A janela message-only do atalho global (`HwndSource`) herdava o direito de foco concedido ao processo recém-iniciado | `ExtendedWindowStyle = WS_EX_NOACTIVATE` (+ `WindowStyle = 0`) no `HwndSource` do atalho; o loop também ignora o próprio processo e mantém o último jogo medido | `HotkeyTests.Hotkey_window_is_message_only_and_invisible` + validação com a cena demo | Toda janela auxiliar de um overlay precisa de `NOACTIVATE`, até as invisíveis/message-only |
| Nome da GPU (RTX 4060 Ti) não aparecia no overlay | A lista de GPUs do LibreHardwareMonitor era montada uma única vez na abertura; se o driver (NVAPI) ainda não estava pronto (ex.: iniciar com o Windows), a placa ficava fora até reiniciar o app. O cadastro de adaptadores do `GpuActivity` também era lido só uma vez | Recria as GPUs quando falta o fabricante da placa em uso (a cada 30 s, até 10 vezes); relê o cadastro do DirectX quando surge um LUID novo; o nome vem do registro do DirectX (escrito pelo driver, vale para qualquer placa) quando o LHM não casa a placa | `Shortens_hardware_names` (modelos recentes) e `Adapters_registry_read_gives_pci_ids_and_names` | Não depender de uma lista de modelos nem de uma leitura única no boot: usar o nome que o driver registra no Windows |
