from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import sys
root, publish, output = map(Path, sys.argv[1:])
with ZipFile(output, 'w', ZIP_DEFLATED, compresslevel=3) as z:
    for path in publish.iterdir():
        if path.is_file(): z.write(path, 'publicar/'+path.name)
    for folder in ['bin/scrcpy','engine/runtime','engine/LICENCIAS','assets/img']:
        for path in (root/folder).rglob('*'):
            if path.is_file() and not path.is_symlink() and '__pycache__' not in path.parts:
                z.write(path, path.relative_to(root).as_posix())
    for path in (root/'engine').iterdir():
        if path.is_file() and path.suffix in ('.py','.txt','.md'): z.write(path,path.relative_to(root).as_posix())
    for name in ['LICENSE','NOTICE.md','Ryses.bat','versiones.json']:
        z.write(root/name,name)
print(output, output.stat().st_size, flush=True)
