# Protocolo de bateria dos mouses Compx/VXE (VID 0x3554)

Observado no dongle 2.4G do Redragon King Pro 4K. Não há documentação pública; isto foi descoberto por tentativa e validado contra o nível de bateria real. Implementação: `CompxDongleSource` em `Sources.cs`.

## Como achar o canal

Entre os dispositivos HID do dongle, o canal certo tem:

- relatório de entrada e de saída de **17 bytes**;
- página de uso `0xFF02` (fabricante);
- relatório de saída com **report id 8**.

O app testa assim todo dispositivo com VID `0x3554` e também qualquer outro com essa mesma assinatura (outras marcas do mesmo chip).

## Requisição

17 bytes enviados como relatório de saída:

| Byte | Valor |
|---|---|
| 0 | `0x08` (report id) |
| 1 | `0x04` (comando de leitura de bateria) |
| 2–15 | `0x00` |
| 16 | checksum |

Checksum: `(0x55 − soma dos bytes 0..15) & 0xFF`. A soma **inclui** o byte 0 (report id). Sem isso o dongle responde com dados inválidos.

## Resposta

17 bytes lidos como relatório de entrada:

| Byte | Significado |
|---|---|
| 0 | `0x08` (report id) |
| 1 | `0x04` (eco do comando; outras respostas são descartadas e o app lê até 6 relatórios) |
| 2 | `0` quando a resposta é válida; diferente de 0 = mouse dormindo/desligado |
| 6 | porcentagem (0–100) |
| 7 | carregando (diferente de 0 = sim) |
| 8–9 | tensão da bateria em mV (big-endian) |

Se o byte 2 for diferente de 0, a porcentagem for maior que 100 ou porcentagem e tensão forem 0, o app mostra "mouse dormindo/desligado". Sem resposta em 800 ms o detalhe é "sem resposta".

## Validação para outros fabricantes

Para dispositivos que não são VID `0x3554`, a resposta só é aceita se `byte 2 == 0`, porcentagem entre 1 e 100 e tensão entre 3000 e 4500 mV. Caso contrário o app registra no log uma linha `vendor VID:PID: ...` e ignora o aparelho.

## Fone MCHOSE V9 Pro (VID 0x291D, PID 0x385D) — não testado

Implementação: `MchoseSource` em `VendorSources.cs`. Baseado em protocolo documentado por projetos da comunidade (HeadsetControl, Device-Battery-Info, MCHOSE_Battery_Tray); sem confirmação em aparelho real.

- Canal: coleção HID com página `0xFF90`, uso `0x0001`, relatórios de 64 bytes.
- Pedido: `55 65 01` seguido de zeros. A documentação da comunidade escreve o `0x55` no primeiro byte; o app tenta essa forma e, se não houver resposta, tenta com um byte `00` (report id) na frente.
- Resposta: `55 65 [nível] [estado]`. O app ignora outros relatórios (ex.: `55 11 02`, notificação de conexão).

| Estado (byte 3) | Significado |
|---|---|
| `0x02` | Na bateria; byte 2 é a porcentagem (passos de 10%). O app deixa "carregando" desconhecido neste caso, porque alguns firmwares respondem `02` mesmo carregando, e estima pela subida do nível |
| `0x00` ou `0x03` | Cabo ligado, carregando; o nível fica congelado no valor de quando o cabo entrou |
| `0x1A` | Fone desligado |

Sem resposta = fone desligado ou fora do alcance. O firmware pode mudar a resposta. O mesmo VID:PID pode ser compartilhado por outros modelos MCHOSE; o app não consegue distingui-los.

## Mouse AJAZZ com dongle 2.4G 8K (VID 0x3151) — não testado

Implementação: `AjazzSource` em `VendorSources.cs`. Só considera dispositivos cujo nome contém "AJAZZ", porque teclados de outras marcas usam o mesmo VID e não devem receber o comando.

- Canal: coleção `0xFFFF` uso `0x0002`, feature report de 65 bytes.
- Pedido: `SetFeature` de 65 bytes: `00 F7 00 ...` (report id 0, comando `F7`, sem checksum).
- Espera de ~30 ms, depois `GetFeature` do relatório `05` (se falhar, tenta o id `00`).
- Resposta: a porcentagem fica no byte 3 do buffer (`05 00 00 PP ...`). Só vale entre 1 e 100; `0` significa sem leitura (mouse dormindo), nunca 0%.
- Não há bit de "carregando" documentado; o app estima pela subida do nível.

## Bateria padrão HID

`StandardHidSource` lê aparelhos que expõem bateria no padrão USB HID, por feature report. Usos aceitos: `0x00060020` (Battery Strength), `0x00850066` (RemainingCapacity) e `0x00850065` (AbsoluteStateOfCharge). Aparelhos VID `0x3554` são pulados porque o canal de fabricante já cobre.

## Bluetooth

`BluetoothSource` usa `CfgMgr32` (`CM_Get_Device_ID_List` em `BTHLE` e `BTHENUM`, depois `CM_Get_DevNode_PropertyW`):

| Propriedade | GUID | pid |
|---|---|---|
| Bateria (%) | `{104EA319-6EE2-4701-BD47-8DDBF425BBE5}` | 2 |
| Nome | `{b725f130-47ef-101a-a5f1-02608c9eebac}` | 10 |
| Conectado | `{83DA6326-97A6-4088-9453-A1923F573B29}` | 15 |

O Windows só preenche a bateria de aparelhos que a anunciam pelo perfil padrão (BLE Battery Service ou HFP). Se o Windows não mostra, o app também não mostra.
