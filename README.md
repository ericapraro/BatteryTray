# BatteryTray — Monitor de bateria

Aplicativo de bandeja para Windows 10/11 que mostra o nível de bateria de mouses, teclados, fones, controles e do notebook. Cada aparelho ganha um ícone com o desenho do tipo (mouse, teclado, fone...) e uma bateria preenchida com o nível e o número.

Nasceu para ler a bateria de um **Redragon King Pro 4K** ligado pelo dongle 2.4G, que o software do fabricante não mostra.

## Recursos

- Ícone por aparelho com a bateria preenchida (verde acima de 50%, âmbar acima de 20%, vermelho abaixo) e o número dentro. Raio quando está carregando; cinza quando o aparelho está desconectado.
- Escolha, por aparelho, onde mostrar: **Nenhum**, **Bandeja**, **Barra de tarefas** (ao lado esquerdo do relógio) ou **Ambos**.
- Funciona em vários monitores: o ícone da barra de tarefas aparece em cada barra e some só no monitor que está com um app em tela cheia.
- Renomear aparelhos e trocar o tipo do ícone (Mouse, Teclado, Fone, Controle, Notebook, Outro).
- Remover da lista aparelhos desconectados (botão **Remover**, com confirmação). Se o aparelho conectar de novo, aparece como novo.
- Aparelhos que não informam se estão carregando (ex.: mouse AJAZZ) têm o "carregando" estimado: se o nível sobe entre duas leituras, o ícone mostra o raio; se desce, o raio some. O detalhe indica "(estimado)".
- Se uma leitura falha por um instante (sem resposta, erro), o ícone mantém o último nível colorido por até 3 leituras seguidas, em vez de ficar cinza.
- Aviso de bateria baixa em 20%, 15%, 10% e 5%.
- Iniciar com o Windows (ligado por padrão).
- Interface em tema escuro, com intervalo de atualização configurável (10 s a 3600 s, padrão 60 s).
- Instância única: abrir de novo mostra um aviso de que já está rodando.

## Aparelhos suportados

| Tipo | Como é lido | Observação |
|---|---|---|
| Mouse Redragon King Pro 4K com dongle 2.4G (e outros do chip Compx/VXE, VID `3554`) | Protocolo de fabricante via HID | Ver [docs/PROTOCOLO.md](docs/PROTOCOLO.md) |
| Fone MCHOSE V9 Pro com dongle 2.4G (VID `291D`, PID `385D`) | Comando `55 65 01` na coleção `FF90:0001` | **Não testado** com o aparelho real. Nível em passos de 10%. Ver [docs/PROTOCOLO.md](docs/PROTOCOLO.md) |
| Mouse AJAZZ com dongle 2.4G 8K (VID `3151`, ex.: PID `402D`, `5007`) | Feature report `F7` na coleção `FFFF:0002` | **Não testado** com o aparelho real. Sem indicação de carregando no protocolo (o app estima pela subida do nível) |
| Outros dongles 2.4G com o mesmo canal de fabricante | Mesmo protocolo, com validação da resposta | Experimental. Só aparece se a resposta parecer uma bateria |
| Aparelhos com bateria no padrão HID | Feature report (usos `0x00060020`, `0x00850066`, `0x00850065`) | Alguns fones e teclados |
| Mouses, teclados e fones Bluetooth | Propriedade de bateria do Windows (CfgMgr32) | Só aparece se o Windows mostrar a bateria do aparelho |
| Controles Xbox | XInput | Nível aproximado (o Windows só informa faixas) |
| Notebook | `PowerStatus` do Windows | |

**Limites:** mouses e fones com dongle proprietário e protocolo desconhecido não aparecem. Não há como adivinhar o protocolo; é preciso o aparelho conectado e um log (ver [Diagnóstico](#diagnóstico)). Os suportes a Ajazz e Mchose vêm de protocolos documentados pela comunidade e ainda não foram confirmados em um aparelho real: se não funcionar, o log mostra as respostas recebidas (linhas `mchose:` e `ajazz:`).

## Usar

1. Baixe `BatteryTray.exe` e execute. Não precisa instalar.
2. O ícone aparece na bandeja (talvez dentro da seta `^`). Clique nele para abrir a janela; clique com o botão direito para o menu.
3. Na janela, escolha em **Mostrar em** onde cada aparelho aparece. Clique no **Nome** para renomear e no **Tipo** para trocar o desenho.

Duas versões do exe:

| Pasta | Tamanho | Precisa do .NET 9 Desktop Runtime? |
|---|---|---|
| `dist/BatteryTray.exe` | pequeno | Sim |
| `dist-standalone/BatteryTray.exe` | ~48 MB | Não. Use este para enviar a outras pessoas |

Para enviar a alguém, use sempre o `dist-standalone`.

## Compilar

Requisitos: .NET SDK 9 e Windows.

```powershell
# debug
dotnet build

# exe pequeno (precisa do runtime)
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist

# exe independente (não precisa de nada instalado)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist-standalone
```

Se o app estiver rodando, o exe fica travado: feche-o (`Stop-Process -Name BatteryTray`) antes de recompilar.

Gerar uma folha com os ícones para conferir o desenho:

```powershell
.\dist\BatteryTray.exe --preview icones.png
```

### Argumentos

| Argumento | Efeito |
|---|---|
| `--tray` | Inicia só na bandeja, sem abrir a janela (usado pelo início automático) |
| `--preview <arquivo.png>` | Gera uma folha de ícones e sai |

## Arquivos do projeto

| Arquivo | Função |
|---|---|
| `Program.cs` | Ponto de entrada, instância única (Mutex `BatteryTray.SingleInstance`), tratamento de erros, `--tray` e `--preview` |
| `TrayApp.cs` | Aplicativo principal: ícones da bandeja, timers, avisos de bateria baixa, junção das fontes de leitura |
| `Sources.cs` | Fontes de leitura: `CompxDongleSource`, `StandardHidSource`, `BluetoothSource`, `XInputSource`, `SystemSource` |
| `VendorSources.cs` | Fontes de fabricante: `MchoseSource` (fone MCHOSE) e `AjazzSource` (mouse AJAZZ) |
| `Models.cs` | `Battery`, `IBatterySource`, `Log` e `DeviceTypes` (tipos e palpite do tipo pelo nome) |
| `Settings.cs` | Configurações em JSON e início automático |
| `SettingsForm.cs` | Janela de configurações (tema escuro) |
| `IconFactory.cs` | Desenho dos ícones com GDI+ |
| `BandForm.cs` | Janela transparente sobre a barra de tarefas, uma por monitor |
| `Diagnostics.cs` | Lista no log os dispositivos HID e Bluetooth do PC |

## Onde ficam os dados

| O quê | Onde |
|---|---|
| Configurações | `%APPDATA%\BatteryTray\settings.json` |
| Erros não tratados | `%APPDATA%\BatteryTray\error.log` |
| Log de execução e diagnóstico | `%TEMP%\batterytray-log.txt` |
| Início com o Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, valor `BatteryTray` = `"<exe>" --tray` |

O app confere o início automático a cada execução e recria a entrada se ela sumiu. Desmarcar **Iniciar com o Windows** na janela é a forma de desligar; a escolha fica salva.

## Como funciona

- **Atualização:** um timer (padrão 60 s) pergunta a todas as fontes. Cada aparelho tem um id estável (`compx:3554:xxxx`, `hidbat:VID:PID`, `xinput:N`, id do nó Bluetooth, `system`). A configuração de cada um (nome, tipo, onde mostrar) é guardada por id.
- **Primeira vez:** o primeiro aparelho encontrado já vem ligado em **Ambos** (bandeja e barra de tarefas). Os demais começam em **Nenhum**. Se nada estiver visível em lugar nenhum, o app mostra um ícone genérico para o usuário conseguir abrir a janela.
- **Bateria na barra de tarefas:** o app não usa a API de ícones da bandeja do Windows para isso. Cria uma janela com transparência por pixel (`UpdateLayeredWindow`) e a posiciona à esquerda da área de notificação (`TrayNotifyWnd`) de cada `Shell_TrayWnd` e `Shell_SecondaryTrayWnd`. A posição é recalculada a cada 700 ms.
- **Tela cheia:** se a janela em primeiro plano cobre um monitor inteiro, a faixa some apenas nesse monitor.
- **Carregando estimado:** para aparelhos sem indicação de carga, o app compara o nível com a leitura anterior: subiu = carregando, desceu = não, igual = mantém o estado anterior. O estado fica só em memória e recomeça ao reiniciar o app.
- **Nível retido:** quando uma leitura volta sem nível e o detalhe começa com "sem " ou "erro" (ou o aparelho está carregando com o nível congelado), o último nível é mantido por até 3 leituras seguidas. Depois disso o ícone fica cinza.
- **Remover aparelho:** apaga o nome, o tipo e o local escolhidos daquele id. Só funciona para aparelhos desconectados.
- **Avisos:** um balão aparece ao cruzar 20%, 15%, 10% e 5%, uma vez por nível, e só para aparelhos mostrados na bandeja ou na barra de tarefas. Os avisos são rearmados quando o aparelho começa a carregar ou a bateria passa de 25%.

## Diagnóstico

Se um aparelho não aparece:

1. Abra o app e espere uns 10 segundos.
2. Abra `%TEMP%\batterytray-log.txt`.
3. O log traz a lista de aparelhos HID (`HID VID:PID | nome | fabricante`, com tamanhos de relatório e usos de cada interface), a lista de nós Bluetooth, as linhas `leitura: N aparelho(s) [...]` e as linhas `vendor VID:PID: ...` quando um dongle foi testado e a resposta não parecia bateria. As linhas `mchose: resposta ...` e `ajazz: resposta ...` mostram os bytes que o dongle respondeu e só aparecem quando a resposta muda; com o aparelho carregando e sem carregar, elas ajudam a achar o bit de carga.

Com esse arquivo dá para ver se o aparelho é compatível ou o que falta. Para pedir suporte a um aparelho novo, informe o modelo e anexe o log.

## Licença

Ainda sem licença definida.
