"""For the isolated build output only. Replays synthetic input instead of opening an audio device."""
import os,sys
from pathlib import Path
if "--devices" in sys.argv:
    print("[]")
    sys.exit()
if "--call" not in sys.argv:
    sys.exit(1)
root=Path(__file__).resolve().parents[6]
sys.path.insert(0,str(root/"tests"))
from call_benchmark import Replay, paced, synth, voice, np
local=os.getenv("ALDEBARAN_PARAKEET")
if local:
    decode=voice.load_parakeet()
    print("asr Parakeet",flush=True)
else:
    voice.model=voice.load("base")
    voice.careful=voice.ThreadPoolExecutor(1).submit(voice.load,"small")
    decode=voice.decode
audio=np.concatenate([np.zeros(12000,dtype="float32"),
    synth("Calcule cinquenta e dois mais noventa."),np.zeros(13500,dtype="float32"),
    synth("Agora vezes dois."),np.zeros(112000,dtype="float32"),
    synth("Pare de ouvir."),np.zeros(64000,dtype="float32")])
voice.open_mic=lambda:(Replay(audio),1)
paused,wake=voice.Event(),voice.Event()
voice.Thread(target=voice.watch_parent,args=(paused,wake),daemon=True).start()
def feed():
    try:yield from voice.capture(paused,streaming=bool(local))
    except EOFError:return
while True:
    voice.call(feed(),lambda line:print(line,flush=True),decode)
    if not paused.is_set():break
    print("muted",flush=True)
    wake.wait()
