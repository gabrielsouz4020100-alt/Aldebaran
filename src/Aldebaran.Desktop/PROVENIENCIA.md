# Aldebaran Atual · Windows x64

Versão modificada em 20/12/2026 a partir do protótipo local ALDEBARAN e de [FreeFall](https://github.com/RandoTechNerd/FreeFall/tree/5e9a38f77743edda6fc7c6762708dac53cc9eefc), de RandoTechNerd e colaboradores. Código desta versão sob GNU GPL v3, conforme LICENSE. Dependências e runtimes mantêm as respectivas licenças.

- A versão anterior adaptava freefall/hands.py com SendInput. A versão Agente substitui essa saída por Windows UI Automation e um indicador independente em AgentPointer.cs, preservando a interpolação cúbica do movimento.
- voice.py adapta a captura com sounddevice e a transcrição faster-whisper da variante local de freefall/voice.py, com idioma português, detecção de pausas, transcrição local e carregamento offline.
- A interface WinUI, os conectores e a execução supervisionada pertencem a esta implementação. Nenhum serviço do FreeFall precisa estar rodando.

Mantenha esta nota, a licença e o código-fonte correspondente ao redistribuir a versão. O projeto fonte está em src/Aldebaran.Desktop e os testes em tests no diretório de trabalho.


