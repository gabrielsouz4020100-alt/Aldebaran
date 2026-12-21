# Adapted from FreeFall voice.py (GPL-3.0). No recording files or network access.
import os
import sys
import re
import json
import time
from collections import deque
from threading import Thread, Event
from concurrent.futures import ThreadPoolExecutor
import sounddevice as sd

def microphones():
    apis = sd.query_hostapis()
    return [{"Id": d["index"], "Label": d["name"] + " · " + apis[d["hostapi"]]["name"]}
            for d in sd.query_devices() if d["max_input_channels"]
            and apis[d["hostapi"]]["name"] in ("Windows WASAPI", "MME") and d["index"] != 0]

if "--devices" in sys.argv:
    print(json.dumps(microphones()))
    sys.exit(0)

import numpy as np
from faster_whisper import WhisperModel
from faster_whisper.vad import get_vad_model

RATE = 16000
SESSION = "--session" in sys.argv
HINT = "Comandos do computador em português do Brasil. Aplicativos: ChatGPT, Claude Code, Brave, Calculadora, Bloco de Notas, Google Chrome, Aldebaran. Role para baixo. Pare de ouvir."
vocabulary=""
CHUNK = 1536  # 96 ms
taps = np.arange(-27,28)
kernel = np.sinc(taps*.30) * np.hamming(len(taps))
kernel = (kernel/kernel.sum()).astype("float32")

class ShortWhisper(WhisperModel):
    # The CPU encoder accepts an even number of mel frames. Keep 1 s of context.
    limit = 3000
    def encode(self, features):
        return super().encode(np.ascontiguousarray(features[..., :self.limit]))

def load(size):
    return ShortWhisper(size, device="cpu", compute_type="int8", local_files_only=True, cpu_threads=4)

def denoise(samples):
    # Attenuate steady noise using the lower envelope of short-time spectra.
    if len(samples)<3200:
        return samples
    x=np.pad(samples,(256,512))
    window=np.hanning(512).astype("float32")
    frames=np.lib.stride_tricks.sliding_window_view(x,512)[::128]
    spec=np.fft.rfft(frames*window,axis=1)
    power=np.abs(spec)**2
    floor=np.quantile(power,.25,axis=0)
    gain=np.sqrt(np.clip(1-2.0*floor/(power+1e-10),.12,1.))
    filtered=np.fft.irfft(spec*gain,axis=1)*window
    out=np.zeros_like(x)
    for i,row in enumerate(filtered):
        out[i*128:i*128+512]+=row
    return out[256:256+len(samples)]/1.5

def normalize(samples):
    samples = samples - samples.mean()
    peak = max(.001, float(np.max(np.abs(samples))))
    return samples * min(18., .85/peak)

def recognize(engine, audio, fast):
    engine.limit = min(3000,max(520,(len(audio)//160+106)//2*2))
    segments = list(engine.transcribe(audio,language="pt",beam_size=3 if fast else 2,
        temperature=0, best_of=1, condition_on_previous_text=False, vad_filter=False,
        initial_prompt=HINT if fast else None,hotwords=vocabulary or None, without_timestamps=True,max_new_tokens=40 if len(audio)<4*RATE else 96)[0])
    text = " ".join(s.text.strip() for s in segments if s.no_speech_prob < .68)
    text = re.sub(r"^(.{5,}?[.?!])(?:\s+\1)+$", r"\1", text.strip(),flags=re.I)
    repeat=re.match(r"^(.{4,}?[.!?])\s+(.+)$",text)
    if repeat:
        first,tail=repeat.groups()
        if len(tail)>=len(first)-1 and ((first.lower()+" ")*15).startswith(tail.lower()):
            text=first
    # A repeated fragment is not a sequence of authorized actions.
    if re.search(r"\b((?:\w+[\s,.;!?]+){2,8})\1\1",text+" ",re.I):
        return "", -10
    if text and ("Comandos do computador em" in text or "Aplicativos:" in text):
        return "", -10
    return text, min((s.avg_logprob for s in segments), default=-10.)

def explicit_followup(text):
    # "Agora, vezes 2" refers to the previous turn, not a missing operand.
    return bool(re.fullmatch(r"(?:e\s+)?agora[,\s]+(?:vezes|mais|menos|dividido por)\s+\d{1,12}[.?!]?",text.strip(),re.I))

# Adapted from Freefall audio/utterance.py (see Freefall-MIT.txt).
def audible(audio):
    # Float32 mono. Allow quiet microphones down to -65 dBFS.
    window=RATE*30//1000
    if not len(audio):return False
    power=np.add.reduceat(audio*audio,np.arange(0,len(audio),window))
    return bool(np.max(power)>window*10**(-6.5))

def spoken(text):
    # Strip only known annotations. Never remove negations or arithmetic in brackets.
    text=re.sub(r"[\[(\*]\s*(?:blank_audio|silence|silêncio|noise|ruído|música|music|risos|coughs?)\s*[\])\*]|[♪♫]+"," ",text,flags=re.I)
    return " ".join(text.split()) if any(c.isalnum() for c in text) else ""

def navigation_retry(text):
    # Restrict the second pass to malformed commands. "Fique" by itself is not a click.
    if re.match(r"^(?:flick|fique|click|cliquei)\s+(?:no|na|em)\s+(?:campo|bot[aã]o|link|menu)\b",text,re.I):
        return r"^(?:clique|clica|clicar)\s+(?:no|na|em)\s+(?:campo|bot[aã]o|link|menu)\b"
    return None

def decode(audio):
    if not audible(audio):return ""
    original=audio
    audio=normalize(denoise(audio))
    text,score=recognize(model,audio,True)
    # A missing operand can look confident in noisy speech.
    incomplete = (not explicit_followup(text) and len(re.findall(r"\d+",text))==1 and
                  re.search(r"\b(multipli\w*|vezes|mais|menos|divid\w*|somar|calcul\w*)\b",text,re.I))
    # Retry a short, malformed launch verb with the independent recognizer.
    retry_verb = re.match(r"^(?:avery|avena|abriu|abril|inci)\b",text,re.I) and len(text.split())<=7
    # Split verb from Whisper. Preserve the entire search query for user review.
    text=re.sub(r"^pesquis\s+e(?=\s+(?:no|na)\s+(?:navegador|internet|google)\b)","Pesquise",text,flags=re.I)
    retry_navigation=navigation_retry(text)
    if (retry_navigation or retry_verb or incomplete or not text or score < -.51) and careful and careful.done() and not careful.exception():
        second,confidence=recognize(careful.result(),normalize(original),False)
        complete=incomplete and len(re.findall(r"\d+",second))==2 and confidence>-.62
        recovered=retry_verb and confidence>-.50 and re.match(r"^(?:abra|abre|abri|abrir|abram|inicie)\b",second,re.I)
        if retry_navigation:
            def tail(phrase):
                return re.findall(r"\w+",phrase.casefold())[1:]
            if confidence>-.55 and tail(text)==tail(second) and re.match(retry_navigation,second,re.I) and not re.search(r"\b(não|nao|nunca|cancele|depois)\b",second,re.I):
                text,score="Clique "+text.split(maxsplit=1)[1],confidence
        elif second and (not text or confidence>score or complete or recovered):
            text,score=second,confidence
    if not text or score < -.85 or re.search(r"legendas pela comunidade|amara\.org|inscreva.se no canal",text,re.I):
        return ""
    return spoken(text)

def load_parakeet():
    from pathlib import Path
    import onnx_asr
    import onnxruntime as ort
    directory=Path(os.environ.get("ALDEBARAN_PARAKEET",Path(__file__).parent/"parakeet"))
    if not all((directory/f).is_file() for f in ("config.json","vocab.txt","encoder-model.int8.onnx","decoder_joint-model.int8.onnx")):
        raise FileNotFoundError("Parakeet INT8")
    options=ort.SessionOptions()
    options.intra_op_num_threads=4
    options.inter_op_num_threads=1
    options.add_session_config_entry("session.intra_op.allow_spinning","0")
    net=onnx_asr.load_model("nemo-parakeet-tdt-0.6b-v3",directory,quantization="int8",
                            sess_options=options,providers=["CPUExecutionProvider"])
    def transcribe(samples):
        if not audible(samples):return ""
        text=net.recognize(normalize(samples),sample_rate=RATE)
        return spoken(text)
    net.recognize(np.zeros(RATE,dtype=np.float32),sample_rate=RATE)
    return transcribe

def open_mic():
    selected=int(os.environ.get("ALDEBARAN_MIC","-1"))
    default=sd.query_devices(kind="input")
    wasapi=next((d["index"] for d in sd.query_devices() if d["max_input_channels"]
        and d["name"]==default["name"] and sd.query_hostapis(d["hostapi"])["name"]=="Windows WASAPI"),None)
    device=selected if selected>=0 else wasapi
    if device is not None:
        info=sd.query_devices(device,"input")
        try:
            return sd.InputStream(device=device,channels=min(2,info["max_input_channels"]),
                samplerate=48000,dtype="float32",latency="low"),3
        except sd.PortAudioError:
            if selected>=0 and int(info["default_samplerate"])!=44100: raise
    return sd.InputStream(device=selected if selected>=0 else None,channels=1,samplerate=RATE,dtype="float32"),1

def utterance():
    for event, data in capture():
        if event=="commit":
            return data

def capture(paused=None,streaming=False):
    # Only this producer owns the audio stream. Recognition never blocks it.
    vad=get_vad_model()
    pre=deque(maxlen=8)
    frames=[]
    voiced=quiet=0
    active=False
    mic,factor=open_mic()
    with mic:
        yield "listening",None
        while True:
            if paused is not None and paused.is_set():
                return
            data,overflow=mic.read(CHUNK*factor)
            if overflow:
                frames.clear()
                pre.clear()
                active=False
                voiced=quiet=0
                yield "overflow",None
                continue
            if data.shape[1]>1:
                data=data[:,int(np.argmax(data.std(axis=0)))]
            else:
                data=data[:,0]
            frame=np.convolve(data,kernel,"same")[::3] if factor==3 else data.copy()
            frame=frame-frame.mean()
            rms=float(np.sqrt(np.mean(frame*frame)))
            pre.append(frame)
            # Keep draining completed turns while the next VAD window fills.
            if len(pre)<3:
                yield "level",(min(100,round(rms*670)),0)
                continue
            probs=vad(normalize(np.concatenate(pre))).reshape(-1)
            speech=rms>.00045 and float(np.max(probs[-4:]))>(.28 if active else .52)
            yield "level",(min(100,round(rms*670)),int(active or speech))
            if not active:
                voiced=voiced+1 if speech else 0
                if voiced>=2:
                    frames=list(pre)
                    active=True
                    yield "start",None
                continue
            frames.append(frame)
            if speech and quiet>=1:
                yield "resume",None
            quiet=0 if speech else quiet+1
            if streaming and not quiet and len(frames)>=13 and len(frames)%3==1:
                yield "progress",np.concatenate(frames)
            if quiet==1:
                yield "draft",np.concatenate(frames)
            if len(frames)>=150 and quiet<4:
                yield "overflow",None
                pre.clear()
                frames=[]
                voiced=quiet=0
                active=False
                continue
            if quiet>=4:
                yield "commit",np.concatenate(frames)
                pre.clear()
                frames=[]
                voiced=quiet=0
                active=False

def call(events,emit,recognizer=decode):
    # Speculate on pauses, but never authorize an action on an unfinished phrase.
    pending=deque()
    draft=None
    preview=False
    pause=None
    probe=None
    show_probe=False
    next_probe=0
    def run(samples,started):
        value=recognizer(samples).replace("\n"," ").replace("\t"," ")
        return value,round((time.monotonic()-started)*1000)
    def flush(wait=False):
        while pending and (wait or pending[0][0].done()):
            job,at=pending.popleft()
            value,ms=job.result()
            lag=round((time.monotonic()-at)*1000)
            if lag>4500:
                emit("stale")
            else:
                emit(f"final\t{ms}\t{lag}\t{value}")
    with ThreadPoolExecutor(max_workers=1) as decoder:
        for event,data in events:
            flush()
            if event in ("progress","level") and probe and probe.done():
                if not probe.cancelled() and not probe.exception():
                    value,ms=probe.result()
                    next_probe=time.monotonic()+min(2.0,ms/1000)
                    if show_probe and value:emit("partial\t"+value)
                probe=None
            if event=="progress":
                now=time.monotonic()
                if not pending and not draft and not probe and now>=next_probe:
                    probe=decoder.submit(run,data,now)
                    show_probe=True
                continue
            if event in ("draft","commit","overflow","start","resume"):
                show_probe=False
                if probe:probe.cancel()
            if event=="level" and draft and draft.done() and not preview and not draft.cancelled():
                preview=True
                if not draft.exception() and draft.result()[0]:
                    emit("partial\t"+draft.result()[0])
            if event=="level":
                emit(f"level {data[0]} {data[1]}")
            elif event=="draft":
                pause=time.monotonic()-CHUNK/RATE
                preview=False
                if not pending:
                    draft=decoder.submit(run,data,time.monotonic())
            elif event=="commit":
                if len(pending)>=3:
                    while pending:
                        pending.popleft()[0].cancel()
                    emit("overload")
                job=draft or decoder.submit(run,data,time.monotonic())
                pending.append((job,pause if pause is not None else time.monotonic()))
                pause=None
                draft=None
                emit("decoding")
                flush()
            elif event in ("resume","overflow"):
                if draft:
                    draft.cancel()
                draft=None
                pause=None
                emit(event)
            else:
                emit(event)
        flush(True)

def watch_parent(paused,wake):
    global vocabulary
    # The pipe closes if the window crashes. No orphaned microphone process.
    for line in sys.stdin:
        if line.startswith("apps "):
            vocabulary=line[5:].strip()[:160]
        elif line.strip()=="mute":
            wake.clear()
            paused.set()
        elif line.strip()=="resume":
            paused.clear()
            wake.set()
    os._exit(0)

if __name__=="__main__":
    local=None
    fallback=None
    if "--call" in sys.argv and os.environ.get("ALDEBARAN_ASR")!="whisper":
        try:
            local=load_parakeet()
        except Exception as error:
            fallback=type(error).__name__
    if not local:model=load("base")
    careful=None
    if "--check" in sys.argv:
        print("ready",flush=True)
    elif "--call" in sys.argv:
        if "--prepare" in sys.argv:
            get_vad_model()
            print("prepared",flush=True)
            command=sys.stdin.readline().strip()
            if not re.fullmatch(r"start -?\d+",command):sys.exit(0)
            os.environ["ALDEBARAN_MIC"]=command.split()[1]
        if fallback:print("asr-fallback "+fallback,flush=True)
        paused,wake=Event(),Event()
        Thread(target=watch_parent,args=(paused,wake),daemon=True).start()
        with ThreadPoolExecutor(max_workers=1) as executor:
            if not local:careful=executor.submit(load,"small")
            print("asr "+("Parakeet" if local else "Whisper"),flush=True)
            while True:
                call(capture(paused,streaming=bool(local)),lambda line:print(line,flush=True),local or decode)
                print("muted",flush=True)
                wake.wait()
    elif SESSION:
        with ThreadPoolExecutor(max_workers=1) as executor:
            careful=executor.submit(load,"small")
            for command in sys.stdin:
                if command.strip()!="listen":break
                sample=utterance()
                print("decoding",flush=True)
                t=time.perf_counter()
                text=decode(sample).replace("\n"," ")
                print(f"{round((time.perf_counter()-t)*1000)}\t{text}",flush=True)
                del sample
    else:
        print("ready",flush=True)
        sample=sd.rec(8*RATE,samplerate=RATE,channels=1,dtype="float32",blocking=True)
        print(decode(sample[:,0]),flush=True)
