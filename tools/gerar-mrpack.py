"""Gera um modpack .mrpack (Modrinth) por perfil a partir do catalogo.json do instalador."""
import hashlib, json, sys, urllib.request, zipfile
from pathlib import Path

MC, LOADER = "1.21.11", "0.20.1"
PERFIS = {"leve": "Leve", "medio": "Médio", "ultra": "Ultra"}
raiz = Path(__file__).resolve().parent.parent
cat = {x["Id"]: x for x in json.loads((raiz / "catalogo.json").read_text(encoding="utf-8"))}
saida = raiz / "modpacks"
saida.mkdir(exist_ok=True)

cache = {}
def info(item):
    if item["Id"] not in cache:
        req = urllib.request.Request(item["Url"], headers={"User-Agent": "WeekMine-modpack"})
        dados = urllib.request.urlopen(req, timeout=120).read()
        sha256 = hashlib.sha256(dados).hexdigest().upper()
        if sha256 != item["Sha256"].upper():
            sys.exit(f"SHA-256 diferente do catalogo: {item['Id']}")
        cache[item["Id"]] = {"sha1": hashlib.sha1(dados).hexdigest(),
                             "sha512": hashlib.sha512(dados).hexdigest(), "size": len(dados)}
    return cache[item["Id"]]

def com_dependencias(ids):
    tudo, fila = [], list(ids)
    while fila:
        i = fila.pop(0)
        if i in tudo:
            continue
        tudo.append(i)
        fila += cat[i]["Depende"]
    return tudo

for perfil, nome in PERFIS.items():
    ids = com_dependencias([i for i, x in cat.items() if perfil in x["Perfis"]])
    arquivos = []
    for i in ids:
        x, h = cat[i], info(cat[i])
        arquivos.append({
            "path": f"{x['Destino']}/{urllib.request.unquote(x['Url'].rsplit('/', 1)[1])}",
            "hashes": {"sha1": h["sha1"], "sha512": h["sha512"]},
            "env": {"client": "required", "server": "unsupported"},
            "downloads": [x["Url"]],
            "fileSize": h["size"],
        })
    indice = {"formatVersion": 1, "game": "minecraft", "versionId": "1.0.0",
              "name": f"WeekMine {nome}", "summary": f"Perfil {nome} do servidor WeekMine",
              "files": arquivos, "dependencies": {"minecraft": MC, "fabric-loader": LOADER}}
    destino = saida / f"WeekMine-{nome.replace('é', 'e')}.mrpack"
    with zipfile.ZipFile(destino, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("modrinth.index.json", json.dumps(indice, indent=2, ensure_ascii=False))
    print(f"{destino.name}: {len(arquivos)} arquivos")
