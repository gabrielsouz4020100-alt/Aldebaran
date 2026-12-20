"""Manual voice benchmark. Uses SAPI memory streams, never the microphone or speakers."""
import sys, win32com.client as com
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src' / 'Aldebaran.Desktop'))
sys.argv.append("--session")
import voice
import numpy as np,contextlib,io,time
voice.model=voice.load("base")
voice.careful=voice.ThreadPoolExecutor(1).submit(voice.load,"small")
class Mic:
    def __enter__(self):return self
    def __exit__(self,*args):pass
    def read(self,k):
        global data
        if len(data)<k:raise ValueError("no endpoint")
        x,data=data[:k],data[k:]
        return x[:,None],False
voice.open_mic=lambda:(Mic(),1)
def simulate(audio):
    global data
    data=np.pad(audio,(8000,40000))
    with contextlib.redirect_stdout(io.StringIO()):
        try: sample=voice.utterance()
        except ValueError:print("no endpoint",file=sys.stderr);return
    t=time.perf_counter()
    print(voice.decode(sample),round(time.perf_counter()-t,2),flush=True)
s=com.Dispatch("SAPI.SpVoice")
s.Voice=s.GetVoices("Language=416").Item(0)
for sentence in ("Abra a calculadora e multiplique trinta e cinco por doze.", "Abra o bloco de notas.", "Calcule cinquenta e dois mais noventa.", "Abra o navegador Brave.", "Qual é o texto dessa janela?", "Role para baixo.", "Pare de ouvir."):
    print(sentence)
    stream=com.Dispatch("SAPI.SpMemoryStream")
    fmt=com.Dispatch("SAPI.SpAudioFormat")
    fmt.Type=18
    stream.Format=fmt
    s.AudioOutputStream=stream
    s.Speak(sentence)
    audio=voice.np.frombuffer(bytes(stream.GetData()),dtype=voice.np.int16).astype("float32")/32768.
    simulate(audio)
    simulate(audio*.08+np.random.default_rng(22).normal(0,.001,len(audio)).astype("float32"))
