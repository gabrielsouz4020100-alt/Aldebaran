# ALDEBARAN

Assistente experimental para Windows x64 em português brasileiro. A chamada permanece ouvindo durante a execução e responde em texto. A transcrição usa Whisper local. O modo de chamada não usa a API Realtime.

## Como usar

Selecione o microfone e o provedor e clique em **Iniciar chamada por voz**. Experimente “preciso fazer uma anotação”, “minimize ele” ou “quanto dá 52 mais 90?” seguido de “agora vezes dois”. Faça uma pausa entre pedidos.

- “Cancelar” interrompe a ação em curso e limpa a fila. Ações concluídas permanecem feitas.
- “Na verdade, abra a calculadora” substitui o pedido em andamento após o reconhecimento da correção.
- “Silenciar microfone” pausa a captura. Use Retomar na interface.
- “Pare de ouvir” ou Esc encerra a chamada.
- A visão começa ativa. Diga “pausar visão” ou desative a chave antes de trabalhar com dados sensíveis. Pedidos visuais podem enviar a janela ativa ao provedor selecionado. Pedidos que dependem do modelo podem enviar texto e contexto. Revise as confirmações antes de autorizar ações.

## Compilar no PowerShell

Use Windows 11 x64, .NET SDK 10 e Python 3.11 x64. Execute na raiz do repositório. A preparação inicial baixa pacotes e modelos. Para o provedor ChatGPT instale o Codex e faça login. Os demais provedores usam a configuração indicada na interface.

```powershell
py -3.11 -m venv .venv
$env:ALDEBARAN_PYTHON = (Resolve-Path .venv/Scripts/python.exe).Path
& $env:ALDEBARAN_PYTHON -m pip install -r requirements.txt
& $env:ALDEBARAN_PYTHON -c "from faster_whisper.utils import download_model; download_model('base'); download_model('small')"
dotnet build src/Aldebaran.Desktop -c Release
& ./src/Aldebaran.Desktop/bin/Release/net10.0-windows10.0.19041.0/win-x64/Aldebaran.Desktop.exe
```

Defina ALDEBARAN_PYTHON novamente ao iniciar em outro terminal. O reconhecimento em uso exige os modelos em cache.

## Verificação

```powershell
dotnet run --project tests
& $env:ALDEBARAN_PYTHON tests/call_benchmark.py
```

O segundo teste requer voz SAPI em português do Brasil. Mede do último som acima do limiar até a transcrição final. O painel estima o início do silêncio pelo detector de fala. Cada medida exclui o tempo de execução da ação.

Com o build Release fechado, execute `./tests/verify-call.ps1` em uma sessão gráfica de teste. Ele substitui temporariamente o script de voz na saída de compilação, usa fala sintética e abre a Calculadora do Windows. Não inicie outra instância desse build durante o teste.

Consulte [Continuidade](CONTINUIDADE.md) e [Proveniência](src/Aldebaran.Desktop/PROVENIENCIA.md). Licença GPLv3.
