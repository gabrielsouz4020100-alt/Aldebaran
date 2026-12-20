"""Replay a paced call through the real VAD and decoder. No microphone, speaker or network."""
import sys
import time
from pathlib import Path
import numpy as np
import win32com.client as com
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"src"/"Aldebaran.Desktop"))
import voice

def synth(sentence):
    tts=com.Dispatch("SAPI.SpVoice")
    tts.Voice=tts.GetVoices("Language=416").Item(0)
    stream=com.Dispatch("SAPI.SpMemoryStream")
    fmt=com.Dispatch("SAPI.SpAudioFormat")
    fmt.Type=18
    stream.Format=fmt
    tts.AudioOutputStream=stream
    tts.Speak(sentence)
    return np.frombuffer(bytes(stream.GetData()),dtype=np.int16).astype("float32")/32768.

class Replay:
    def __init__(self,audio):
        self.audio=audio
        self.pos=0
    def __enter__(self):
        self.start=time.monotonic()
        return self
    def __exit__(self,*args):return False
    def read(self,k):
        if self.pos+k>len(self.audio):raise EOFError()
        self.pos+=k
        time.sleep(max(0,self.start+self.pos/16000-time.monotonic()))
        return self.audio[self.pos-k:self.pos,None],False
def paced(source):
    voice.open_mic=lambda:(source,1)
    try: yield from voice.capture()
    except EOFError: return

def test_overlap():
    from threading import Event
    release=Event()
    results=[]
    def mock(s):
        assert release.wait(1)
        return s
    def events():
        yield "draft","partial"
        yield "resume",None
        yield "commit","first"
        yield "start",None
        yield "commit","second"
        release.set()
    voice.call(events(),results.append,mock)
    assert [r.split("\t")[-1] for r in results if r.startswith("final")]==["first","second"]
    print("OK capture overlaps inference; partial discarded")

if __name__=="__main__":
    test_overlap()
    assert voice.decode(np.zeros(16000,dtype="float32"))==""
    assert voice.audible(np.full(480,.001,dtype="float32"))
    assert voice.spoken("[BLANK_AUDIO] (ruído) ♪")==""
    assert voice.spoken("[música] Não abra a calculadora.")=="Não abra a calculadora."
    assert voice.spoken("calcule (5+2)*3")=="calcule (5+2)*3"
    assert voice.explicit_followup("Agora, vezes 2.")
    assert not voice.explicit_followup("Multiplique 52")
    assert not voice.explicit_followup("Agora 52 vezes")
    assert not voice.explicit_followup("Agora vezes 2,5")
    voice.model=voice.load("base")
    voice.careful=voice.ThreadPoolExecutor(1).submit(voice.load,"small")
    phrases=["Abra o bloco de notas.", "Calcule cinquenta e dois mais noventa.", "Role para baixo.", "Pare de ouvir."]
    frames=[np.zeros(9000,dtype="float32")]
    ends=[]
    for phrase in phrases:
        samples=synth(phrase)
        ends.append((sum(map(len,frames))+np.flatnonzero(np.abs(samples)>.003)[-1]+1)/voice.RATE)
        frames.extend((samples,np.zeros(12000,dtype="float32")))
    frames.append(np.zeros(32000,dtype="float32"))
    source=Replay(np.concatenate(frames))
    results=[]
    latency=[]
    def emit(line):
        if not line.startswith("level"):print(round(time.monotonic()-source.start,2),line,flush=True)
        if line.startswith("final"):
            latency.append(round(1000*(time.monotonic()-source.start-ends[len(results)])))
            results.append(line)
    voice.call(paced(source),emit)
    assert len(results)==len(phrases),results
    print("ms from last sound to text",latency,"median",np.median(latency))
    for line,expected in zip(results,["bloco de notas","52 mais 90","para baixo","de ouvir"]):
        assert expected in line.lower(),line
