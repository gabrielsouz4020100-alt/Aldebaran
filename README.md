# ALDEBARAN

Assistente experimental para Windows x64 em português brasileiro. A chamada permanece ouvindo durante a execução e responde em texto. A chamada usa Parakeet local quando instalado, com Whisper como alternativa. O modo de chamada não usa a API Realtime.

## Como usar

Selecione o microfone e o provedor e clique em **Iniciar chamada por voz**. Experimente “preciso fazer uma anotação”, “minimize ele” ou “quanto dá 52 mais 90?” seguido de “agora vezes dois”. Faça uma pausa entre pedidos.

- “Cancelar” interrompe a ação em curso e limpa a fila. Ações concluídas permanecem feitas.
- “Na verdade, abra a calculadora” substitui o pedido em andamento após o reconhecimento da correção.
- “Silenciar microfone” pausa a captura. Use Retomar na interface.
- “Pare de ouvir” ou Esc encerra a chamada.
- A visão começa ativa. Diga “pausar visão” ou desative a chave antes de trabalhar com dados sensíveis. Pedidos visuais podem enviar a janela ativa ao provedor selecionado. Pedidos que dependem do modelo podem enviar texto e contexto. Revise as confirmações antes de autorizar ações.

## Acompanhamento da tela na chamada

Com a visão ativa, a prévia e o OCR acompanham localmente a janela em foco. A atualização depende da captura e do tempo de leitura. Silenciar, pausar a visão ou encerrar limpa a prévia. Na chamada com ChatGPT, marque a caixa de compartilhamento para autorizar o envio da janela em foco nos pedidos visuais até o fim da chamada. Isso pode incluir imagens, textos e controles privados. A opção inicia desligada em cada chamada. Diga “pausar compartilhamento” para interromper e “Aldebaran, retomar compartilhamento” para voltar à configuração da chamada. Sem a caixa marcada, a autorização é por tarefa. O aplicativo não transmite vídeo contínuo ao provedor.

- Diga “mostrar números” com o Brave em foco e depois “clique no número três”. Os marcadores duram 25 segundos. O assistente compara nome, papel, posição e endereço do link com uma nova leitura da página. Se a página mudar, peça os números novamente. O limite é de 60 alvos por vez.
- No WhatsApp Web, diga “selecione a conversa” e o nome completo visível. A seleção verifica a célula de título e separa o horário. Uma seleção não autoriza o envio de mensagens.
- Diga “volte” ou “avance” para navegar no histórico e “role para baixo” ou “role para cima” para rolar. Na chamada, pedidos explícitos de pesquisa no navegador enviam a consulta ao Google em uma nova aba.
- No Brave, diga “troque de aba”, “volte uma aba”, “clique na aba do WhatsApp” ou “clique no botão nova guia”. “Clique no WhatsApp” prioriza uma aba visível e única no navegador em foco. Uma variante fonética não deve abrir uma conversa ou enviar mensagens.
- Se o Windows não expuser um controle por nome, uma linha de texto única reconhecida por OCR pode gerar uma proposta de clique. Confira a prévia. O Aldebaran confere a posição novamente antes de agir.
- Para abrir aplicativos, o assistente retoma uma janela ou usa Win+E, a barra de endereços e o ícone na pasta Aplicativos. O endereço virtual vem de uma lista fixa. Não digita comandos ditados no terminal. O Explorador precisa exibir a barra de endereços e a lista de itens. Se a confirmação falhar, a janela pode ficar aberta. A abertura direta do Claude Code por terminal foi desativada.

### Referências de navegação

O [Playwright MCP](https://github.com/microsoft/playwright-mcp) usa uma representação estruturada da página. O [agent-browser](https://github.com/vercel-labs/agent-browser) usa referências locais a cada observação. O [Vimium](https://github.com/philc/vimium) oferece marcadores para links. A implementação aqui usa a acessibilidade do Windows, sem instalar extensões ou abrir uma porta de depuração. Alguns sites não expõem todos os controles.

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

## Chamada com Parakeet

Após preparar o ambiente Whisper, execute na raiz do projeto no mesmo PowerShell.

```powershell
& $env:ALDEBARAN_PYTHON -m pip install -r requirements-parakeet.txt
& $env:ALDEBARAN_PYTHON setup_parakeet.py ./parakeet
$env:ALDEBARAN_PARAKEET = (Resolve-Path ./parakeet).Path
& ./src/Aldebaran.Desktop/bin/Release/net10.0-windows10.0.19041.0/win-x64/Aldebaran.Desktop.exe
```

O instalador verifica os quatro arquivos por SHA-256. Defina a variável de caminho novamente em outro terminal. Na chamada, o nome do motor ativo aparece no painel. Só a frase final entra na fila de ações. A transcrição parcial pode mudar.

- Diga “quando eu disser contas, abra a calculadora” e depois “abra contas”. Use “listar atalhos de voz” ou “esquecer atalhos de voz”. Os apelidos duram uma chamada.
- Diga “mude para a aba do GitHub” mesmo em outro aplicativo. A janela em foco tem prioridade. Sem correspondência nela, o assistente busca uma aba única nos navegadores Brave, Chrome, Edge e Firefox via acessibilidade do Windows. A busca tem limite de cinco segundos.
- Diga “liste as janelas”, “vá para a janela do Brave” ou “mude para” seguido de parte do título. Janelas minimizadas também aparecem. Se o aplicativo tiver várias janelas, o pedido de abertura prioriza a janela visível mais à frente. Para distinguir janelas com títulos parecidos, diga mais palavras do título.
- “Abra o navegador” usa a associação HTTPS do Windows para Brave, Chrome, Edge ou Firefox. “Brave” sozinho retoma uma janela. “ChatGPT no Brave” seleciona uma janela do Brave cujo título contém ChatGPT. Para uma aba em segundo plano, diga “mude para a aba ChatGPT”.
- Após “listar aplicativos”, o próximo pedido pode ser apenas o nome de um aplicativo do catálogo de voz por até 20 segundos. Depois de selecionar uma janela, diga “minimize ela”.
- Para encadear, diga “vá para a aba Projetos e clique em Testar”. Se a seleção não for confirmada, a sequência para. O clique exige um alvo identificável. No navegador, um link HTTPS com nome exato ou um botão comum de navegação pode ser acionado diretamente. O assistente verifica o endereço após seguir um link. Mudança de pixels isolada não conclui a tarefa.
- Com a visão ativa, diga “onde fica o botão Salvar?” ou “clique no botão Salvar”. Ações sensíveis, cliques físicos por OCR e alvos incertos continuam sujeitos a confirmação. O filtro de risco é heurístico e não conhece toda a lógica de cada site.

Para reproduzir os testes, execute `& $env:ALDEBARAN_PYTHON tests/continuous.py` e `./tests/verify-call.ps1` após compilar. Ambos usam voz sintética PT-BR. O segundo abre uma cópia temporária da interface e usa a Calculadora do Windows.

A implementação toma como referência funcional o [Rasante](https://github.com/Bjorncarioca/rasante/tree/1492bc5e4d2bd063a119db6846467ad6c00bf802). O modelo Parakeet é obtido separadamente de [istupakov no Hugging Face](https://huggingface.co/istupakov/parakeet-tdt-0.6b-v3-onnx).

## Verificação

```powershell
dotnet run --project tests
& $env:ALDEBARAN_PYTHON tests/call_benchmark.py
```

O segundo teste requer voz SAPI em português do Brasil. Mede do último som acima do limiar até a transcrição final. O painel estima o início do silêncio pelo detector de fala. Cada medida exclui o tempo de execução da ação.

Com o build Release fechado, execute `./tests/verify-call.ps1` em uma sessão gráfica de teste. Ele substitui temporariamente o script de voz na saída de compilação, usa fala sintética e abre a Calculadora do Windows. Não inicie outra instância desse build durante o teste.

Consulte [Continuidade](CONTINUIDADE.md) e [Proveniência](src/Aldebaran.Desktop/PROVENIENCIA.md). Licença GPLv3.

## Contas e modelos

Encerre a chamada para editar as configurações. No motor ChatGPT, use **+ Outra conta** e conclua o login no navegador com a conta desejada. O seletor permite alternar entre a conta principal do Codex e os perfis numerados. A abertura do app seleciona a principal. Os perfis adicionais usam CODEX_HOME próprios em %LOCALAPPDATA%\Aldebaran\Profiles. O Codex gerencia as credenciais. Não compartilhe essas pastas. A lista de modelos depende do cache de cada perfil e pode mostrar apenas “padrão”.

Para pesquisar modelos por chave, selecione OpenAI, NVIDIA NIM, Anthropic ou um roteador FreeLLMAPI. Abra **Chave e roteamento**, informe a chave e clique em **Buscar modelos da API**. Filtre pelo nome e selecione o resultado. A lista depende do endpoint /v1/models do provedor. Acesso ao catálogo não garante suporte a chat ou visão. A chave digitada permanece na memória até mudar de provedor ou fechar a janela.

## Contexto do Windows

O app indexa aplicativos compatíveis ao iniciar. Durante a chamada, nomes de aplicativos disponíveis e em foco ajudam o Whisper local. O reconhecimento ainda pode errar nomes e números. A abertura automática usa nomes normalizados com correspondência única. O índice é atualizado ao reabrir.

Com visão ativa durante a chamada, o OCR local lê a janela acompanhada aproximadamente a cada dois segundos. O indicador mostra horário e quantidade de caracteres. O app mantém apenas a leitura recente em memória e descarta o contexto ao trocar de janela, silenciar, pausar a visão ou encerrar. Conteúdo sensível pode aparecer na leitura. Desative a visão antes de abrir material privado. Pedidos visuais mais complexos ainda enviam uma nova captura ao provedor escolhido.

Experimente “qual janela está aberta?”, “leia a tela”, “quais janelas estão abertas?” e “listar aplicativos”. Essas consultas são locais. Para uma lista longa, consulte a área Resposta.

## Atalhos de voz e métricas

O nome precisa vir junto de uma ação. Exemplos aceitos incluem “abrir calculador”, “abre o calculator”, “abrir calc”, “abra o VS Code”, “abra o explorador” e “inicie o bloco notas”. O arquivo Core/Engine/AppCommands.cs define as variantes. A aproximação por distância de edição só cobre nomes longos da lista e exige um vencedor claro. O Windows precisa localizar um único aplicativo compatível. A correspondência exata anterior continua disponível para os demais aplicativos.

### Reproduzir o ensaio

Com o ambiente Python configurado e voz SAPI pt-BR, execute na raiz do projeto.

```powershell
& $env:ALDEBARAN_PYTHON tests/intent_benchmark.py "$env:TEMP/aldebaran-metricas.tsv"
dotnet run --project tests -- --metrics "$env:TEMP/aldebaran-metricas.tsv"
```

O ensaio usa 14 frases sintéticas em duas condições, totalizando 20 comandos de abertura e 8 controles negativos. A taxa de erro de palavras (WER) soma substituições, inserções e omissões e divide pela quantidade de palavras da referência. A medição de latência de decodificação exclui inicialização, detecção de pausa e automação. A avaliação C# compara o destino local com uma lista fixa sem abrir programas nem consultar o modelo remoto.

| Configuração inicial | WER | Mediana de decodificação | P95 | Comandos corretos antes e depois de ajustar a interpretação |
| --- | ---: | ---: | ---: | ---: |
| Base com segunda leitura | 53,9% | 503 ms | 1760 ms | 10 → 13 de 20 |
| Base | 25,5% | 511 ms | 704 ms | 10 → 12 de 20 |
| Small | 52,0% | 1154 ms | 1370 ms | 11 → 15 de 20 |

A comparação acima reaproveita as mesmas transcrições. Uma repetição longa no teste de Visual Studio Code elevou a WER. Nenhum destino incorreto foi escolhido e nenhum controle negativo virou abertura local. Os resultados não avaliam decisões do modelo remoto.

Na rodada com limite para repetições e segunda leitura seletiva, a configuração híbrida acertou 14 de 20, com WER de 21,6%, mediana de 308 ms e P95 de 1049 ms. A carga do computador variou entre rodadas. O ensaio de quatro frases com detecção de pausa registrou mediana de 549 ms após o último som. As duas amostras de áudio com “calculator” ainda falharam, embora a transcrição escrita acione o aplicativo correto. Este conjunto serviu para ajustar as regras. A generalização para fala humana precisa de validação independente.

Referências técnicas usadas para comparação incluem [faster-whisper](https://github.com/SYSTRAN/faster-whisper), [JiWER](https://github.com/jitsi/jiwer) e [RapidFuzz](https://github.com/rapidfuzz/RapidFuzz). Os cálculos de distância e WER são locais e não exigem instalar bibliotecas adicionais.

### Claude Code e reconhecimento em duas etapas

“Abra o Claude Code” inicia o executável local em %USERPROFILE%\.local\bin\claude.exe sem argumentos. A pasta inicial é a do usuário. O atalho é separado do Claude Desktop e do OpenCode. Se a transcrição resultar em “CloudCode” ou “CloshCode” junto de um verbo de abertura, o destino será Claude Code. O restante de uma frase não é enviado ao terminal.

O primeiro reconhecimento usa redução de ruído. Nos casos duvidosos, a segunda leitura usa o sinal original normalizado. O programa não salva gravações. Na bateria sintética de 28 amostras, após ajustar também o vocabulário, houve 15 acertos em 20 aberturas, nenhum destino incorreto e nenhuma abertura nos oito controles negativos. Mediana de decodificação de 270 ms e P95 de 977 ms. O conjunto original não inclui Claude Code. Esses valores não medem a resposta do microfone real.
