# Aldebaran Atual · Windows x64

Versão modificada em 20/12/2026 a partir do protótipo local ALDEBARAN e de [FreeFall](https://github.com/RandoTechNerd/FreeFall/tree/5e9a38f77743edda6fc7c6762708dac53cc9eefc), de RandoTechNerd e colaboradores. Código desta versão sob GNU GPL v3, conforme LICENSE. Dependências e runtimes mantêm as respectivas licenças.

- A versão anterior adaptava freefall/hands.py com SendInput. A versão Agente substitui essa saída por Windows UI Automation e um indicador independente em AgentPointer.cs, preservando a interpolação cúbica do movimento.
- voice.py adapta a captura com sounddevice e a transcrição faster-whisper da variante local de freefall/voice.py, com idioma português, detecção de pausas, transcrição local e carregamento offline.
- A interface WinUI, os conectores e a execução supervisionada pertencem a esta implementação. Nenhum serviço do FreeFall precisa estar rodando.

Mantenha esta nota, a licença e o código-fonte correspondente ao redistribuir a versão. O projeto fonte está em src/Aldebaran.Desktop e os testes em tests no diretório de trabalho.



## Freefall para macOS e adaptação para Windows

O arquivo freefall-main.zip fornecido para estudo traz licença MIT, reproduzida em Freefall-MIT.txt. É uma fonte adicional, distinta do código GPLv3 descrito acima. O ALDEBARAN continua sob GPLv3.

- src/freefall/audio/utterance.py orientou o filtro de energia em blocos de 30 ms, a limpeza conservadora de marcações de ruído e os comandos de parada com cortesia.
- app/Sources/FreefallClient/FrameGate.swift orientou o descarte de quadros inalterados. O Windows compara um resumo dos bytes JPEG e renova o OCR após 12 segundos mesmo sem mudança.
- src/freefall/audio/early.py e voice.py serviram para comparação da transcrição antecipada. O ALDEBARAN aguarda a frase final antes de executar.
