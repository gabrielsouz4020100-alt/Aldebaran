"""PT-BR continuous speech test. No microphone, speaker or real application actions."""
from call_benchmark import voice, Replay, synth, np
import time

def test_draft():
    lines=[]
    def sample():
        yield "progress","abrir calculadora"
        time.sleep(.03)
        yield "progress","abrir calculadora"
        yield "draft","abrir calculadora"
        yield "resume",None
        yield "commit","não abrir calculadora"
    voice.call(sample(),lines.append,lambda value:value)
    assert any(x.startswith("partial\t") for x in lines),lines
    assert [x.split("\t")[-1] for x in lines if x.startswith("final\t")]==["não abrir calculadora"],lines

if __name__=="__main__":
    test_draft()
    decode=voice.load_parakeet()
    phrases=["Abra o Claude Code.", "Abra a calculadora.", "Quanto dá cinquenta e sete menos um?", "Agora vezes dois.", "Pare de ouvir."]
    frames=[np.zeros(9000,dtype="float32")]
    ends=[]
    for phrase in phrases:
        audio=synth(phrase)
        ends.append((sum(map(len,frames))+np.flatnonzero(np.abs(audio)>.003)[-1]+1)/16000)
        frames.extend((audio,np.zeros(16000,dtype="float32")))
    frames.append(np.zeros(32000,dtype="float32"))
    source=Replay(np.concatenate(frames))
    voice.open_mic=lambda:(source,1)
    def events():
        try:yield from voice.capture(streaming=True)
        except EOFError:return
    final=[]
    def emit(line):
        if line.startswith("partial"):print(line)
        if line.startswith("final"):
            print(round(1000*(time.monotonic()-source.start-ends[len(final)])),line,flush=True)
            final.append(line)
    voice.call(events(),emit,decode)
    assert len(final)==len(phrases) and all(x.split("\t")[-1] for x in final)
