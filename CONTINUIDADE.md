# Continuidade do ALDEBARAN

A branch main é a referência para novas alterações. A importação inicial preservou o protótipo e substituiu o caminho pessoal do Python por configuração via ALDEBARAN_PYTHON. Os binários anteriores não são atualizados pelo Git.

## Caminho de uma fala

1. Em src/Aldebaran.Desktop/voice.py, capture lê blocos de 96 ms. A primeira janela de silêncio inicia o reconhecimento. Se a fala retorna, o rascunho perde a validade. Quatro blocos silenciosos confirmam a frase. O programa continua consultando resultados durante o preenchimento do buffer seguinte. O modelo small só é consultado quando já carregado.
2. Views/HandsFree.cs exibe o evento partial e só enfileira final. Cancelamento e correções passam antes da fila. Core/Engine/CallSession.cs mantém até três pedidos em espera e descarta os que esperaram mais de 15 segundos. Conversation mantém aplicativo e resultado anterior durante a chamada.
3. VoiceTurn tenta cálculo, navegação, abertura local, visão e planejamento. O modelo externo ainda pode levar segundos. A abertura de aplicativo espera uma mudança de foco por até 600 ms. Isso não comprova que a janela correta já está pronta.
4. Views/CalculatorAction.cs verifica foco, visor e fórmula antes de prosseguir. Core/Engine/AgentPointer.cs controla a duração do indicador. Preserve as verificações ao ajustar velocidade.

## Evidências e limites

Teste local em Windows x64 com quatro frases SAPI PT-BR. Intervalo em ms do último som detectado à transcrição final, sem tempo de inicialização ou ação.

| Pedido | Antes | Depois |
| --- | ---: | ---: |
| Abrir Bloco de Notas | 825 | 544 |
| Calcular 52 mais 90 | 847 | 457 |
| Rolar para baixo | 818 | 459 |
| Parar de ouvir | 810 | 435 |
| Mediana | 821,5 | 458 |

A amostra é pequena e a carga do computador varia. A transcrição inicial escreveu “Calculi”, aceita pelo analisador aritmético. No primeiro ensaio gráfico, a segunda fala levou 1,63 s a partir da pausa estimada. A latência não é garantida.

## Próxima validação

- Usar o microfone real em ambiente silencioso e com ruído. Testar pausas no meio da frase, nomes de aplicativos, negação, correções e números. Medir separadamente transcrição, fila e execução.
- Testar “na verdade” durante uma consulta longa e verificar se o pedido antigo deixa de produzir ações. O cancelamento ocorre após reconhecer a frase. O reconhecimento em andamento pode ocupar o único decodificador mesmo quando o rascunho é descartado.
- Validar o provedor escolhido e a visão com uma janela de teste sem dados privados. A suíte padrão usa respostas simuladas para conectores.
- Para frases longas, estudar transcrição incremental com contexto. Hoje o reconhecimento começa na pausa e a captura tem limite de cerca de 14 s por trecho. Não executar fragmentos provisórios.

## Ensaio gráfico final

O teste verify-call.ps1 passou com pausa, retomada, 52 + 90 = 142, agora vezes dois = 284 e encerramento por voz. As ações passaram de 2,4 e 2,3 segundos para 1,8 e 1,5 segundos após reduzir a animação. O painel mediu 767 e 1533 ms de reconhecimento no ensaio final. A entrada foi sintética e a Calculadora real.

## Atualização de contexto local

- Views/LocalContext.cs atualiza OCR e vocabulário local. Views/HandsFree.cs indexa o AppsFolder, separa consultas locais de inspeção pelo modelo e indica tempo de fila e ação.
- Views/Accounts.cs permite alternar perfis. Core/Engine/ModelCatalog.cs consulta apenas provedores cadastrados. O cliente HTTP da janela não segue redirecionamentos.
- Testar uma segunda conta com login interativo e validar a chave no provedor escolhido. Os testes automatizados usam respostas simuladas, inclusive para chaves inválidas.
- A captura contínua acompanha uma janela por vez. A imagem é descartada após o OCR. Verificar consumo em máquinas mais lentas e estabilidade em janelas sem suporte a PrintWindow.
