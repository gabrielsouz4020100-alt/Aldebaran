"""Download the optional Parakeet v3 INT8 ONNX files. Run outside a call."""
from pathlib import Path
import hashlib,sys,urllib.request,shutil

revision="2b137ccbd5ba5421c1e1391a227af0ab94a9beb5"
source=f"https://huggingface.co/istupakov/parakeet-tdt-0.6b-v3-onnx/resolve/{revision}/"
files={
    "config.json":"eaab520009b972fb278a2ecdadb80661031aac7d14cda8b23b6a89eefe1ddd1c",
    "vocab.txt":"d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d",
    "decoder_joint-model.int8.onnx":"d72f8bc415771d70a03ce0bc5cb4d585ea1affb38d6c8177b44552915e5863b6",
    "encoder-model.int8.onnx":"e8d4ad9e39f32d3fa75d7b688bd125fb9e4e471f84ef633254d8407982c80642"
}
def valid(file,expected):
    if not file.is_file():return False
    with file.open("rb") as handle:
        return hashlib.file_digest(handle,"sha256").hexdigest()==expected

if __name__=="__main__":
    folder=Path(sys.argv[1])
    folder.mkdir(parents=True,exist_ok=True)
    for name,expected in files.items():
        file=folder/name
        if valid(file,expected):continue
        temp=file.with_suffix(file.suffix+".part")
        print(name,flush=True)
        with urllib.request.urlopen(source+name,timeout=180) as response,temp.open("wb") as out:
            shutil.copyfileobj(response,out)
        if not valid(temp,expected):raise ValueError("SHA-256 inválido para "+name)
        temp.replace(file)
