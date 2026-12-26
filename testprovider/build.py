"""Build the separate test mod. Run from any directory after building Aura."""
import json, subprocess, zipfile
from pathlib import Path
base = Path(__file__).resolve().parent
root = base.parent
info = json.loads((base/'modinfo.json').read_text())
filename = f"{info['modid']}_{info['version']}.zip"
def build():
    subprocess.run(['dotnet','build','AuraTestProvider.csproj','-c','Release','-p:UseSharedCompilation=false'],cwd=base,check=True)
    pack()
    kit()
def pack(folder=root/"dist"):
    output = folder/filename
    output.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(output,'w',zipfile.ZIP_DEFLATED) as z:
        z.write(base/'modinfo.json','modinfo.json')
        z.write(base/'bin/Release/net10.0/AuraTestProvider.dll','AuraTestProvider.dll')
        z.write(root/'LICENSE','LICENSE')
        for path in sorted((base/'assets').rglob('*')):
            if path.suffix not in {'.json','.vsh','.fsh'}: continue
            if path.suffix=='.json': json.loads(path.read_text())
            z.write(path,path.relative_to(base).as_posix())
    with zipfile.ZipFile(output) as z:
        assert z.testzip() is None and [s for s in z.namelist() if s.endswith('.dll')]==['AuraTestProvider.dll']
        for ext in (".vsh",".fsh"):
            shader="assets/auratestprovider/shaders/ripple"+ext
            if z.read(shader)!=(base/shader).read_bytes():
                raise ValueError(f"Incorrect test shader in archive: {shader}")
    print(output)

def kit(folder=root/"dist"):
    output = folder/filename
    guide = root/'docs/AuraTestProvider.md'
    aura = folder/f"aura_{info['dependencies']['aura']}.zip"
    with zipfile.ZipFile(aura) as z:
        if z.read('Aura.dll') != (root/'bin/Release/net10.0/Aura.dll').read_bytes():
            raise ValueError("Repackage Aura from the same build used to compile the provider.")
    target = folder/f"aura-test-kit_{info['version']}.zip"
    with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED) as z:
        for path in (guide, aura, output, root/'LICENSE'):
            z.write(path,path.name)
    with zipfile.ZipFile(target) as z:
        assert z.testzip() is None
    print(target)

if __name__=='__main__': build()
