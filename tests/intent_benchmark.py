"""Offline PT-BR command corpus. Synthetic audio only. Emit TSV for the .NET intent evaluator."""
from call_benchmark import voice, synth, np
import sys,time,re,unicodedata
from pathlib import Path

def words(text):
    text=unicodedata.normalize("NFD",text.lower())
    return re.findall("[a-z0-9]+","".join(c for c in text if not unicodedata.combining(c)))

def edits(a,b):
    row=list(range(len(b)+1))
    for i,x in enumerate(a,1):
        nxt=[i]
        for j,y in enumerate(b,1):
            nxt.append(min(nxt[-1]+1,row[j]+1,row[j-1]+(x!=y)))
        row=nxt
    return row[-1]

cases=[
("Abra a calculadora.","calculadora"),("Abrir calculador.","calculadora"),
("Abre o calculator.","calculadora"),("Agora abra o ChatGPT.","chatgpt"),
("Abre o navegador Brave.","brave"),("Abra o bloco de notas.","bloco de notas"),
("Inicie o Visual Studio Code.","visual studio code"),("Abra o Obsidian.","obsidian"),
("Abre o Edge.","microsoft edge"),("Abrir explorador de arquivos.","explorador de arquivos"),
("Não abra a calculadora.","-"),("Digite abrir calculadora.","-"),
("A calculadora está aberta?","-"),("Não abra o Brave.","-")]
if __name__=="__main__":
    voice.vocabulary="ChatGPT, Brave, Calculadora, Bloco de Notas, Microsoft Edge, Obsidian"
    if sys.argv[2:]==["parakeet"]:
        local=voice.load_parakeet()
    else:
        voice.model=voice.load("base")
        voice.careful=voice.ThreadPoolExecutor(1).submit(voice.load,"small")
        small=voice.careful.result()
    corpus=[]
    for phrase,target in cases:
        x=synth(phrase)
        noisy=x*.08+np.random.default_rng(22).normal(0,.001,len(x)).astype("float32")
        for kind,s in [("clean",x),("noise",noisy)]:
            corpus.append((phrase,target,kind,np.pad(s,(6400,3200))))
    with Path(sys.argv[1]).open("w",encoding="utf-8") as out:
        for mode in (sys.argv[2:] or ("hybrid","base","small")):
            latency=[]
            errors=count=0
            for phrase,target,kind,x in corpus:
                start=time.perf_counter()
                if mode=="parakeet":
                    text=local(x)
                elif mode=="hybrid":
                    text=voice.decode(x)
                else:
                    text,score=voice.recognize(voice.model if mode=="base" else small,voice.normalize(voice.denoise(x)),mode=="base")
                    if score<-.85:text=""
                ms=round((time.perf_counter()-start)*1000)
                latency.append(ms)
                errors+=edits(words(phrase),words(text))
                count+=len(words(phrase))
                print(mode,kind,target,phrase,ms,text.replace("\n"," ").replace("\t"," "),sep="\t",file=out,flush=True)
            print(mode,len(latency),"WER",round(errors/count,3),"p50/p95 ms",np.percentile(latency,[50,95]),flush=True)
