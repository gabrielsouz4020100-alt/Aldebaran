"""Independent decoder stub. No microphone, network, or model download."""
from call_benchmark import voice, np
from concurrent.futures import Future
voice.model=object()
voice.careful=Future()
voice.careful.set_result(object())
audio=np.zeros(16000,dtype=np.float32)
audio[2000:4000]=0.4
def check(first,second,want):
    calls=[]
    def recognize(engine,samples,fast):
        calls.append(fast)
        return (first if fast else second),-.22
    voice.recognize=recognize
    actual=voice.decode(audio)
    assert actual==want,(actual,want)
    assert calls==([True,False] if second else [True]),calls
check("Flick no campo Nome da estrela.","Clique no campo Outro.","Flick no campo Nome da estrela.")
check("Flick no campo Nome da estrela.","Clique no campo nome da estrela","Clique no campo Nome da estrela.")
check("Fique no botão Verificar.","Fique no botão Verificar.","Fique no botão Verificar.")
check("Fique no botão Verificar.","Não clique no botão Verificar.","Fique no botão Verificar.")
check("Não clique no botão Verificar.",None,"Não clique no botão Verificar.")
check("Fique aqui.",None,"Fique aqui.")
check("Pesquis e no navegador por estrela Aldebaran.",None,"Pesquise no navegador por estrela Aldebaran.")
print("OK 7 regressões de voz")
