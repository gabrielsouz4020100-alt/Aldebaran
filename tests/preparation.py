"""Check that a prepared worker exits on cancellation without opening capture."""
import subprocess,os,sys,time
for engine in ['auto','whisper']:
 t=time.monotonic()
 p=subprocess.Popen([sys.executable,"src/Aldebaran.Desktop/voice.py","--call","--prepare"],env=dict(os.environ,ALDEBARAN_ASR=engine),stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True)
 try:
  line=p.stdout.readline().strip()
  print(engine,line,round((time.monotonic()-t)*1000))
  assert line=="prepared"
  out,_=p.communicate("cancel\n",timeout=10)
  assert p.returncode==0 and not out
 finally:
  if p.poll() is None:p.kill()
