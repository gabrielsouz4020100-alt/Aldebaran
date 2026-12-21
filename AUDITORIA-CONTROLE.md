# Aldebaran no Windows · auditoria e ensaios

## Como usar

Ative a visão e use o editor de pedidos sem fixar uma janela ou inicie a chamada. Se a opção de ativação pelo nome estiver ligada, comece a frase com “Aldebaran”. O botão de preparação carrega o reconhecedor sem iniciar uma chamada.

| Objetivo | Exemplo | Como conferir |
|---|---|---|
| Ativar um aplicativo | Abra o Brave | O processo deve estar em primeiro plano |
| Selecionar a aba | Vá para a aba Documentação | É preciso haver uma aba identificável por esse nome |
| Navegar | Próxima aba / Volte para a aba anterior / Abra uma nova aba | O navegador precisa expor as abas ao Windows |
| Combinar destino e ação | Na aba Documentação, clique no link Introdução | Confira o alvo antes de autorizar |
| Buscar | No Brave, pesquise no navegador por estrela Aldebaran | Revise a consulta antes de enviar ao Google |
| Preencher sem enviar | Preencha o campo Sobrenome com Silva | Campo editável vazio com nome acessível, uma aprovação e leitura do valor |
| Inspecionar | Compare as opções desta página | O provedor precisa aceitar imagens e ter autorização |
| Interromper | Cancelar / Esc | A primeira opção interrompe a ação. Esc encerra a chamada |

## Comparação do código local

A análise usou as revisões locais indicadas. As referências descrevem soluções observáveis no código de cada projeto. Não identificam o modelo ou a implementação privada do Skydive.

- **FreeFall Windows 5e9a38f.** Em freefall/brain.py, quick resolve pedidos simples e run_loop consulta o modelo com os controles e o retorno de passos anteriores. screen.py enumera janelas, tenta ativá-las, considera pop-ups e complementa a acessibilidade com OCR. freefall.py e voice.py tratam interrupção e ativação. Adaptei a recuperação de foco com uma tentativa limitada de AttachThreadInput e desligamento em finally. Não há toque artificial em Alt. O Aldebaran mantém o executor supervisionado e uma ação visual por vez. A licença GPLv3 e a proveniência continuam na árvore.
- **Rasante 1492bc5.** Em rasante/motor.py, reflexos.py e voo.py, o fluxo combina atalhos locais com decisões visuais, observação após interação e nova consulta quando a página carrega. telas_windows.py associa números a controles, confere a janela, oferece padrões de acessibilidade e observa intervenção do ponteiro. ouvidos.py usa Parakeet e comparação de alternativas de fala. Reimplementei em C# os conceitos de identificação por quadro, interação sem mover o mouse quando possível e reavaliação do destino. Não incorporei código, ativos, modelos ou dependências do Rasante. O classificador acústico de alternativas e a identificação de locutor não foram portados.
- **Aldebaran em bbbac93.** A câmera local fazia OCR periódico, mas o ramo de texto do planejador não podia solicitar visão. O clique por nome aceitava apenas Button exato, falhava sem tentar visão e os dados encaminhados ao modelo excluíam Edit. O fluxo visual ficava associado ao título inicial. Um pedido de abertura podia ser reportado sem conferir o aplicativo em foco. A reprodução mostrou falha de foco no Brave e que a Calculadora minimizada perdia a árvore interna de acessibilidade.

## Ciclo e limites de confiança

1. Só uma transcrição final entra na fila. Correção, cancelamento e silêncio interrompem o turno. O filtro de destinatário continua heurístico. A opção de exigir o nome protege melhor contra outras conversas.
2. Conversation identifica destinos explícitos. Navigation prefere a janela existente e confirma foco e processo. A Calculadora pode aparecer como ApplicationFrameHost. Após restaurar, é obrigatório verificar o processo do visor. As abas da página web não contam como abas do navegador.
3. ControlMap enumera controles, inclusive links e campos. Uma referência numérica é vinculada a uma captura. O executor revê nome, papel, posição, estado e foco antes de agir. A lista para o modelo é limitada a 120 itens. Ações locais usam o Windows e não executam texto ditado no shell.
4. Quando o pedido precisa de interpretação visual, o conector combina imagem, OCR e controles disponíveis. A imagem ainda pode conter dados privados. Oculte-os antes de autorizar. A checagem de senha depende do que o aplicativo expõe ao Windows. Em uma transição de título após clique no navegador, o compartilhamento remoto exige nova autorização e uma captura nova. Cancelar o envio pausa novas solicitações na chamada. “Aldebaran, retomar compartilhamento” permite voltar a solicitar autorização.
5. O clique físico exige prévia e aprovação. A ação é bloqueada se a área mudar, o ponto ficar coberto ou o mouse sair do lugar antes do clique. Foco simples em Edit, marcação e rolagem dispensam o diálogo por passo. Confirmar uma pesquisa permite enviar a consulta ao Google em nova aba. A confirmação de envio não comprova que a página foi lida.
6. O ciclo visual captura o resultado, informa os tempos de decisão, execução e conferência e pode adaptar o passo seguinte. Uma alteração de pixels sozinha não prova conclusão. Um alvo incerto, outra janela inesperada ou ausência de efeito pode pausar a tarefa. Um pedido dividido aceita até quatro partes e o ciclo visual permite até seis ações. O agente não escolhe livremente outras janelas com base em instruções de uma página.

## Ensaios realizados

Use uma sessão de teste do Windows com a tela desbloqueada. Os ensaios gráficos tomam foco e alguns movem o mouse. Não os rode simultaneamente.

| Comando | Evidência e alcance |
|---|---|
| `dotnet run --project tests` | 248 verificações de intenção, permissões, fila, memória, ações e falhas |
| `python tests/navigation_voice.py` | 7 verificações com decodificador controlado, incluindo divergência de alvo |
| `dotnet run --project validation/Brave -- --native` | Calculadora real aberta, minimizada, retomada e conta 35 × 12 conferida no visor de uma nova instância |
| `dotnet run --project validation/Brave` | Perfil temporário, duas janelas, abas por título e posição, campo, botão, link e nova aba |
| `dotnet run --project validation/Brave -- --search` | Também envia a busca pública “estrela Aldebaran” ao Google. O preenchimento de Sobrenome levou 1.691 ms com aprovação simulada, leitura de volta e recusa de sobrescrita |
| `dotnet run --project validation/Windows` | Janela WPF real com planejador programado. Campo, valor, botão, rolagem, destaque e recusa de alvo alterado e foco errado |
| Mesmo projeto com `-- --input` e `-- --pixel` em execuções separadas | Tab, arrasto e clique físico sem Invoke. Uma repetição parou ao detectar deslocamento do mouse. A seguinte passou |
| Mesmo projeto com `-- --model` | Envia imagens da janela sintética ao ChatGPT configurado. O modelo selecionou o campo, digitou Orion, clicou uma vez e leu “Confirmado Orion”. As primeiras três decisões levaram 7.304, 6.874 e 5.643 ms no segundo ensaio. O teste restringe as ações e simula aprovação. Não exercita os diálogos WinUI |
| `python tests/paired_voice.py --navigation` | Áudio SAPI pt-BR em memória, idêntico entre os dois motores. Exige o ambiente Python local com os modelos em cache |

### Voz sintética · execução final

A comparação ignora caixa, pontuação e acentos. Os tempos medem somente decodificação. Não incluem pausa, microfone, fila ou ação.

| Frase | Parakeet em ms | Whisper Base/Small em ms |
|---|---:|---:|
| Próxima aba | 436 | 403 |
| Volte para a aba anterior | 559 | 204 |
| Abra uma nova aba | 541 | 215 |
| Clique no campo Nome da estrela | 525 | 1.194 |
| Clique no botão Verificar estrela | 558 | 985 |
| Pesquise no navegador por estrela Aldebaran | 522 | 572 |
| Mediana | 533 | 487,5 |

Parakeet acertou 6 de 6. Whisper acertou 5 de 6, omitindo o artigo em “para aba anterior”, variante aceita pelo navegador. Na amostra anterior de 16 frases, Brave ainda apareceu como “breve” ou “brev”. Os aliases tratam o comando completo. Brand continua ambíguo. A segunda leitura de clique do Whisper só corrige o verbo se o restante coincidir. A correção de “pesquis e” preserva a consulta.

Não houve teste com a voz do usuário nesta rodada. O ensaio com ChatGPT, a transcrição sintética e os ensaios locais são provas separadas. Não validam todas as combinações, sistemas elevados, todas as versões de navegador ou a experiência completa de uma chamada. O tempo de resposta do modelo ainda é um gargalo.
