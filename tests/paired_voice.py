"""Same synthetic waveforms for both installed engines. No microphone or network."""
import time
start=time.perf_counter()
from intent_benchmark import voice,synth,np,words
print("imports_ms",round(1000*(time.perf_counter()-start)),flush=True)
phrases=["Abrir o Brave.","Tá, abre o Brave.","Abra o navegador Brave.","Abrir bloco de notas.","Abra o ChatGPT.","Abra a calculadora.","Não abra o Brave.","Digite abrir o Brave.","Alexa, abra o Brave.","Abra o Brand.","Próxima aba.","Volte para a aba anterior.","Abra uma nova aba.","Clique no campo Nome da estrela.","Clique no botão Verificar estrela.","Pesquise no navegador por estrela Aldebaran."]
import sys
if "--navigation" in sys.argv:phrases=phrases[-6:]
corpus=[np.pad(synth(p),(6400,3200)) for p in phrases]
voice.vocabulary="ChatGPT, Brave, Calculadora, Bloco de Notas, Microsoft Edge, Obsidian"
for engine in ("Parakeet","Whisper"):
    start=time.perf_counter()
    if engine=="Parakeet":
        decode=voice.load_parakeet()
    else:
        voice.model=voice.load("base")
        voice.careful=voice.ThreadPoolExecutor(1).submit(voice.load,"small")
        voice.careful.result()
        decode=voice.decode
    print(engine,"load_ms",round(1000*(time.perf_counter()-start)),flush=True)
    times=[]
    for p,x in zip(phrases,corpus):
        start=time.perf_counter()
        result=decode(x.copy())
        times.append(round(1000*(time.perf_counter()-start)))
        print(p,result,times[-1],words(p)==words(result),sep=" | ",flush=True)
    print(engine,"median_ms",np.median(times),flush=True)
    del decode
if engine=="Whisper" and "--navigation" not in sys.argv:
    voice.denoise=lambda audio:audio
    times=[]
    for p,x in zip(phrases,corpus):
        start=time.perf_counter()
        result=voice.decode(x.copy())
        times.append(round(1000*(time.perf_counter()-start)))
        print("raw",p,result,times[-1],sep=" | ",flush=True)
    print("raw median_ms",np.median(times))
