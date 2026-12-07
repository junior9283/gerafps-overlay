<p align="center">
  <img src="src/GeraFps/Assets/app.ico" width="72" alt="GeraFPS" />
</p>

<h1 align="center">GeraFPS Overlay</h1>

<p align="center">
  Overlay leve e open source de <b>FPS, uso e temperatura</b> para jogos no Windows.<br/>
  Lightweight, open-source <b>FPS, usage and temperature</b> overlay for PC games on Windows.
</p>

<p align="center">
  <a href="https://github.com/junior9283/gerafps-overlay/releases/latest"><img src="https://img.shields.io/github/v/release/junior9283/gerafps-overlay?label=download&color=2ea043" alt="Download" /></a>
  <a href="https://github.com/junior9283/gerafps-overlay/actions/workflows/build.yml"><img src="https://github.com/junior9283/gerafps-overlay/actions/workflows/build.yml/badge.svg" alt="Build" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6" alt="Windows 10 | 11" />
</p>

<p align="center">
  <a href="#-português">🇧🇷 Português</a> · <a href="#-english">🇺🇸 English</a>
</p>

![GeraFPS Overlay](docs/images/overlay-vertical.png)

---

## 🇧🇷 Português

### O que é

O **GeraFPS** mostra por cima do jogo, em tempo real:

| Grupo | Métricas |
|---|---|
| **FPS** | FPS atual, **1% low** (média dos 1% piores frames dos últimos 10 s) e **frametime** (ms). Com geração de quadros ativa, mostra também os **FPS reais** (renderizados pelo jogo) e os **gerados** separadamente |
| **CPU** | modelo (ex.: Intel Core i5-10500H), uso (%), temperatura (°C), clock médio (GHz) e consumo (W) |
| **GPU** | modelo (ex.: NVIDIA GeForce GTX 1650), uso (%), temperatura, *hot spot*, clock (MHz) e consumo (W) |
| **Memória** | VRAM usada/total e RAM usada/total |
| **Extras** | nome do jogo em foco e relógio |

Cada métrica numérica pode aparecer como **número** ou como **gráfico de linha do tempo** (estilo MSI Afterburner): basta clicar no ícone de gráfico ao lado dela. A atualização vai de **100 ms** a 2 s.

Temperaturas mudam de cor ao passar dos limites de **alerta** e **crítico**, que você configura.

### Prints

| Vertical completo | Uma linha | Mínimo | Com gráficos |
|---|---|---|---|
| ![vertical](docs/images/overlay-vertical.png) | ![horizontal](docs/images/overlay-horizontal.png) | ![mínimo](docs/images/overlay-minimal.png) | ![gráficos](docs/images/overlay-graphs.png) |

| Métricas | Aparência (com as cores dos nomes) |
|---|---|
| ![Configurações: métricas](docs/images/settings.png) | ![Configurações: aparência](docs/images/settings-appearance.png) |

> Os prints usam uma cena de demonstração animada (60 Hz → 60 FPS) incluída em `tools/demo-scene.ps1`.

### Destaques

- **Leve:** cerca de 0,3% da CPU total no PC de teste (1 atualização por segundo), e a captura de FPS desliga sozinha quando o overlay está oculto.
- **Sem injeção no jogo:** o FPS é medido pelo **ETW** do Windows (mesma técnica do PresentMon da Intel). Nenhuma DLL é injetada e nenhum hook é feito no jogo, o que evita problemas com anti-cheat.
- **Geração de quadros (frame generation):** separa os FPS **reais** (renderizados pelo jogo) dos **gerados** por DLSS/FSR/XeSS FG, também sem injeção (veja as perguntas frequentes).
- **DirectX 9–12** pelos eventos de *Present* do DXGI/D3D9 (testado). **Vulkan e OpenGL** são cobertos pelos eventos do kernel gráfico, sem garantia em todos os jogos.
- **NVIDIA, AMD e Intel** (CPU e GPU) suportados via [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). Em notebooks com duas GPUs, mostra a GPU que o jogo está usando e só lê essa (a dedicada ociosa não é acordada à toa). O nome de CPU e GPU vem do próprio driver, então qualquer modelo aparece, inclusive lançamentos. Testado em Intel Core i5-10500H + NVIDIA GTX 1650 (Windows 11).
- **Fácil de configurar:** tela de configurações com métricas, canto, monitor, fonte, cores, opacidade e layout em uma linha.
- **Atalho global** para mostrar/ocultar (padrão `Ctrl+Shift+F12`).
- **Inicia com o Windows** (opcional).
- **Interface em português ou inglês**, conforme o idioma do Windows.

### Instalação

1. Baixe o `GeraFPS-Setup-x.y.z-x64.msi` em **[Releases](https://github.com/junior9283/gerafps-overlay/releases/latest)**.
2. Execute o instalador. Não é preciso instalar .NET nem nada além dele.
   - Se o Windows SmartScreen avisar "aplicativo não reconhecido", clique em **Mais informações → Executar assim mesmo**. O aviso aparece porque o instalador não tem assinatura digital paga; o código-fonte está todo aqui.
3. Abra **GeraFPS Overlay** pelo menu Iniciar e aceite o pedido de administrador (veja o porquê abaixo).
4. Na primeira execução, a tela de configurações abre sozinha. Depois disso o app fica no **ícone da bandeja** (perto do relógio).

#### Temperatura da CPU (driver PawnIO)

Para ler a temperatura da CPU, o Windows exige um driver de kernel assinado. O GeraFPS usa o **[PawnIO](https://github.com/namazso/PawnIO.Setup)**, o mesmo driver do LibreHardwareMonitor. Se ele não estiver instalado:

- vá em **Configurações → Sensores → Instalar driver de temperatura da CPU (PawnIO)**;
- o app baixa o instalador **oficial**, confere a assinatura **SHA-256** e instala em modo silencioso.

Sem o PawnIO, todo o resto funciona normalmente; só a temperatura, o clock e o consumo da CPU aparecem como `--`.

### Como usar

| Ação | Como |
|---|---|
| Mostrar/ocultar overlay | `Ctrl+Shift+F12` (configurável) ou menu da bandeja |
| Abrir configurações | duplo clique no ícone da bandeja |
| Testar mudanças | **Aplicar** (vê na hora) → **Salvar** |
| Sair | menu da bandeja → **Sair** |

**Importante:** coloque o jogo em **Janela** ou **Tela cheia sem bordas (borderless)**. No modo *tela cheia exclusiva* o Windows não deixa nenhuma janela ser desenhada por cima. É a mesma limitação de qualquer overlay que não injeta código no jogo.

As configurações ficam em `%AppData%\GeraFPS\settings.json`.

### Perguntas frequentes

<details><summary><b>Como os quadros gerados (frame generation) são identificados?</b></summary>

Pelo mesmo ETW, sem injeção:

- **Exato:** quando o gerador marca cada quadro como original ou gerado no provedor ETW *Intel-PresentMon*. É o caso do XeSS-FG e do FSR Frame Generation nas versões que emitem esse evento (ex.: FSR FG 4.0 em DX12). Versões mais antigas do FSR FG não emitem.
- **Estimado:** quando o jogo emite marcadores de frame do Reflex (PCL) só para os quadros que ele renderiza, como fazem os jogos com DLSS Frame Generation. Gerados = quadros apresentados − frames do jogo. O valor aparece com `~` no overlay (ex.: `Ger ~180`).
- **Não detectados:** geração sem nenhum desses sinais, como AFMF (driver da AMD), NVIDIA Smooth Motion e Lossless Scaling (outro processo apresenta os quadros). Nesses casos o FPS mostrado é o total, sem separar.

"Real" e "Ger" só aparecem quando há geração de quadros; sem ela, o FPS já é todo real.
</details>

<details><summary><b>Por que pede administrador?</b></summary>

A contagem de frames usa uma sessão ETW de kernel (eventos de *Present* do DirectX/DXGI e do driver gráfico), e a leitura dos sensores da CPU usa o driver PawnIO. As duas coisas exigem privilégio de administrador no Windows. A opção "Iniciar com o Windows" cria uma tarefa agendada com privilégio máximo, para que o UAC não pergunte a cada logon.
</details>

<details><summary><b>Pode dar ban em jogos com anti-cheat?</b></summary>

O GeraFPS não injeta DLL, não lê a memória do jogo e não faz hook em DirectX. Ele só lê eventos públicos do Windows e sensores de hardware, como o Gerenciador de Tarefas e o PresentMon. Ainda assim, cada anti-cheat tem suas regras, então use por sua conta.
</details>

<details><summary><b>O FPS aparece como "--"</b></summary>

- O jogo precisa estar **em foco** (janela ativa).
- O jogo pode estar em **tela cheia exclusiva**: troque para *borderless*.
- Alguns jogos rodam a janela num processo e a renderização em outro (comum em launchers). Nesses casos o FPS pode não aparecer.
</details>

<details><summary><b>Temperatura da GPU aparece, mas a da CPU não</b></summary>

Instale o PawnIO em **Configurações → Sensores**. Em CPUs muito novas, o suporte depende do LibreHardwareMonitor.
</details>

### Compilar a partir do código-fonte

Requisitos: [.NET SDK 10](https://dotnet.microsoft.com/download) e WiX Toolset 5 (`dotnet tool install --global wix --version 5.0.2`).

```powershell
git clone https://github.com/junior9283/gerafps-overlay.git
cd gerafps-overlay
.\build.ps1 -Version 1.0.0        # testes + publish self-contained + MSI em artifacts\
```

Para rodar sem instalar: `dotnet run --project src/GeraFps` (num terminal como administrador).

### Como funciona

```
ETW (DXGI / D3D9 / DxgKrnl Present,  ──► PresentMonitor ──► FPS, 1% low, frametime, reais/gerados (por processo)
     Intel-PresentMon, Reflex PCL)
LibreHardwareMonitor (+ PawnIO)      ──► HardwareMonitor ──► CPU, GPU, VRAM, RAM
                                                     │
              janela em primeiro plano ──► OverlayFormatter ──► OverlayWindow
                                     (transparente, sempre no topo, ignora cliques, não rouba foco)
```

| Pasta | Conteúdo |
|---|---|
| `src/GeraFps` | app WPF (.NET 10) |
| `tests/GeraFps.Tests` | testes unitários (xUnit) |
| `installer` | instalador MSI (WiX 5) |
| `tools` | cena de demonstração, captura de prints e gerador de ícone |
| `docs/testes` | guia da suíte de testes e registro de bugs |

### Contribuindo

Issues e pull requests são bem-vindos. Antes de enviar, rode `dotnet test`.

### Licença

[MIT](LICENSE). Componentes de terceiros: LibreHardwareMonitorLib (MPL-2.0), TraceEvent (MIT) e .NET (MIT). O PawnIO é um projeto separado e não vem embutido no instalador.

---

## 🇺🇸 English

### What it is

**GeraFPS** shows, in real time, on top of your game:

| Group | Metrics |
|---|---|
| **FPS** | current FPS, **1% low** (average of the worst 1% frames over the last 10 s) and **frametime** (ms). With frame generation on, it also shows **real FPS** (rendered by the game) and **generated FPS** separately |
| **CPU** | model (e.g. Intel Core i5-10500H), usage (%), temperature (°C), average clock (GHz) and power (W) |
| **GPU** | model (e.g. NVIDIA GeForce GTX 1650), usage (%), temperature, hot spot, clock (MHz) and power (W) |
| **Memory** | used/total VRAM and used/total RAM |
| **Extras** | focused game name and clock |

Every numeric metric can be shown as a **number** or as a **timeline graph** (MSI Afterburner style): just click the graph icon next to it. Refresh goes from **100 ms** to 2 s.

Temperatures change color when they cross your **warning** and **critical** thresholds.

### Screenshots

| Full vertical | Single line | Minimal | With graphs |
|---|---|---|---|
| ![vertical](docs/images/overlay-vertical.png) | ![horizontal](docs/images/overlay-horizontal.png) | ![minimal](docs/images/overlay-minimal.png) | ![graphs](docs/images/overlay-graphs.png) |

| Metrics | Appearance (with name colors) |
|---|---|
| ![Settings: metrics](docs/images/settings.png) | ![Settings: appearance](docs/images/settings-appearance.png) |

> Screenshots use an animated demo scene (60 Hz → 60 FPS) included in `tools/demo-scene.ps1`. The UI switches to English automatically on non-Portuguese Windows.

### Highlights

- **Lightweight:** about 0.3% of total CPU on the test PC (one update per second). FPS capture turns itself off while the overlay is hidden.
- **No injection:** FPS is measured with Windows **ETW** (the same technique as Intel's PresentMon). No DLL injection and no hooks into the game, which keeps it anti-cheat friendly.
- **Frame generation:** splits **real** FPS (rendered by the game) from FPS **generated** by DLSS/FSR/XeSS FG, also without injection (see the FAQ).
- **DirectX 9–12** through DXGI/D3D9 *Present* events (tested). **Vulkan and OpenGL** are covered by graphics-kernel events, not guaranteed in every game.
- **NVIDIA, AMD and Intel** (CPU and GPU) supported via [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). On dual-GPU laptops, it shows the GPU the game is running on and only reads that one (an idle dedicated GPU is not woken up needlessly). CPU and GPU names come from the driver itself, so any model shows up, new releases included. Tested on Intel Core i5-10500H + NVIDIA GTX 1650 (Windows 11).
- **Easy setup:** settings window for metrics, corner, monitor, font, colors, opacity and single-line layout.
- **Global hotkey** to show/hide (default `Ctrl+Shift+F12`).
- **Start with Windows** (optional).

### Install

1. Download `GeraFPS-Setup-x.y.z-x64.msi` from **[Releases](https://github.com/junior9283/gerafps-overlay/releases/latest)**.
2. Run it. Nothing else is required (the .NET runtime is bundled).
   - If SmartScreen says "unrecognized app", click **More info → Run anyway**. The installer is not code-signed, and the full source is right here.
3. Start **GeraFPS Overlay** from the Start menu and accept the administrator prompt (see why below).
4. On first run the settings window opens. After that the app lives in the **system tray**.

#### CPU temperature (PawnIO driver)

Reading CPU temperatures requires a signed kernel driver. GeraFPS uses **[PawnIO](https://github.com/namazso/PawnIO.Setup)**, the same driver used by LibreHardwareMonitor. If it is missing, go to **Settings → Sensors → Install CPU temperature driver (PawnIO)**. The app downloads the **official** installer, checks its **SHA-256** and installs it silently. Without PawnIO everything else works; only the CPU temperature, clock and power show `--`.

### Usage

| Action | How |
|---|---|
| Show/hide overlay | `Ctrl+Shift+F12` (configurable) or tray menu |
| Open settings | double-click the tray icon |
| Try changes | **Apply** (live) → **Save** |
| Quit | tray menu → **Exit** |

**Important:** run your game in **Windowed** or **Borderless fullscreen**. Windows does not allow any window to be drawn over *exclusive fullscreen*. Every overlay that doesn't inject into the game has this limitation.

Settings are stored in `%AppData%\GeraFPS\settings.json`.

### FAQ

<details><summary><b>How are generated frames (frame generation) detected?</b></summary>

Through the same ETW session, with no injection:

- **Exact:** when the generator tags each frame as original or generated on the *Intel-PresentMon* ETW provider. That is XeSS-FG and FSR Frame Generation in the versions that emit this event (e.g. FSR FG 4.0 on DX12). Older FSR FG versions don't.
- **Estimated:** when the game emits Reflex (PCL) frame markers only for the frames it renders, as games with DLSS Frame Generation do. Generated = presented frames − game frames. Shown with `~` in the overlay (e.g. `Gen ~180`).
- **Not detected:** frame generation without either signal, such as AFMF (AMD driver), NVIDIA Smooth Motion and Lossless Scaling (another process presents the frames). In those cases the FPS shown is the total, not split.

"Real" and "Gen" only appear while frame generation is active; without it, all FPS are real.
</details>

<details><summary><b>Why does it need administrator rights?</b></summary>

Frame counting uses a kernel ETW session (DirectX/DXGI and graphics kernel *Present* events), and CPU sensors use the PawnIO driver. Both require administrator rights on Windows. "Start with Windows" creates a scheduled task with highest privileges, so UAC doesn't prompt at every logon.
</details>

<details><summary><b>Can it get me banned by anti-cheat?</b></summary>

GeraFPS does not inject DLLs, read game memory or hook DirectX. It only reads public Windows events and hardware sensors, like Task Manager and PresentMon do. Still, every anti-cheat has its own rules, so use it at your own discretion.
</details>

<details><summary><b>FPS shows "--"</b></summary>

- The game must be the **focused** window.
- The game may be in **exclusive fullscreen**: switch to borderless.
- Some games render in a different process than the one that owns the window (common with launchers). In those cases FPS may not appear.
</details>

### Build from source

Requirements: [.NET SDK 10](https://dotnet.microsoft.com/download) and WiX Toolset 5 (`dotnet tool install --global wix --version 5.0.2`).

```powershell
git clone https://github.com/junior9283/gerafps-overlay.git
cd gerafps-overlay
.\build.ps1 -Version 1.0.0        # tests + self-contained publish + MSI in artifacts\
```

Run without installing: `dotnet run --project src/GeraFps` (from an elevated terminal).

### Contributing

Issues and pull requests are welcome. Please run `dotnet test` before submitting.

### License

[MIT](LICENSE). Third-party: LibreHardwareMonitorLib (MPL-2.0), TraceEvent (MIT), .NET (MIT). PawnIO is a separate project and is not bundled.
