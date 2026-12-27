"""Build the recording add-on and a separate kit with a previously packaged Aura."""
import json
from pathlib import Path
import subprocess
from zipfile import ZipFile, ZIP_DEFLATED

here = Path(__file__).resolve().parent
root = here.parent
dist = root / 'dist'
info = json.loads((here / 'modinfo.json').read_text())
version = info['version']
runtime = dist / f"aura_{info['dependencies']['aura']}.zip"
addon = dist / f"aurashowcase_{version}.zip"
kit = dist / f"aura-showcase-kit_{version}.zip"


def pack():
    with ZipFile(runtime) as z:
        if z.read('Aura.dll') != (root / 'bin/Release/net10.0/Aura.dll').read_bytes():
            raise ValueError('Use the same Aura build for the reference and the runtime ZIP.')
    files = {'modinfo.json': here / 'modinfo.json', 'LICENSE': root / 'LICENSE',
             'AuraShowcase.dll': here / 'bin/Release/net10.0/AuraShowcase.dll'}
    for asset in (here / 'assets').rglob('*'):
        if asset.suffix in ('.png', '.json'):
            files[asset.relative_to(here).as_posix()] = asset
    with ZipFile(addon, 'w', ZIP_DEFLATED) as z:
        for name, path in files.items():
            z.write(path, name)
    with ZipFile(addon) as z:
        assert not z.testzip() and set(z.namelist()) == set(files)
        lang = json.loads(z.read('assets/aurashowcase/lang/en.json'))
        for key, spec in json.loads((here / 'scenes.json').read_text()).items():
            assert lang['aura-effect-' + key]
            if 'icon' in spec:
                assert z.read('assets/' + spec['icon'].replace(':', '/')).startswith(b'\x89PNG')
    contents = [runtime, addon, root / 'docs/AuraShowcase.md']
    with ZipFile(kit, 'w', ZIP_DEFLATED) as z:
        for path in contents:
            z.write(path, path.name)
    with ZipFile(kit) as z:
        assert not z.testzip() and all(z.read(p.name) == p.read_bytes() for p in contents)
    print(addon, kit, sep='\n')


if __name__ == '__main__':
    subprocess.run(['dotnet', 'build', 'AuraShowcase.csproj', '-c', 'Release', '-warnaserror'], cwd=here, check=True)
    pack()
