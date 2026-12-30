#!/usr/bin/env python3
"""Build Debian amd64 package from the self-contained Linux publish tree."""
from pathlib import Path
import hashlib, gzip, io, tarfile, sys, json, os, time
prefix='usr/lib/saaross-pdf/'
doc='usr/share/doc/saaross-pdf/'
product='saaross-pdf_1.1.0-1_amd64.deb'
epoch=int(os.environ.get('SOURCE_DATE_EPOCH','1798329600'))
def archive(out,entries):
    with gzip.GzipFile(filename='',mode='wb',fileobj=out,compresslevel=6,mtime=epoch) as gz:
        with tarfile.open(fileobj=gz,mode='w|',format=tarfile.GNU_FORMAT) as tar:
            dirs=set()
            for name,(content,mode) in sorted(entries.items()):
                for parent in reversed(Path(name).parents):
                    key=parent.as_posix()
                    if key in dirs:continue
                    dirs.add(key)
                    obj=tarfile.TarInfo('./'+key+'/' if key!='.' else './')
                    obj.type=tarfile.DIRTYPE
                    obj.mode=0o755
                    obj.uname=obj.gname='root'
                    obj.mtime=epoch
                    tar.addfile(obj)
                obj=tarfile.TarInfo('./'+name)
                obj.size=len(content)
                obj.mode=mode
                obj.mtime=epoch
                obj.uname=obj.gname='root'
                tar.addfile(obj,io.BytesIO(content))
def deb(items):
    with open(product,'wb') as out:
        out.write(b'!<arch>\n')
        for n,v in items:
            head=f'{n:<16}{epoch:<12}{0:<6}{0:<6}{"100644":<8}{len(v):<10}'+'\x60\n'
            assert len(head)==60
            out.write(head.encode('ascii')+v)
            if len(v)%2:out.write(b'\n')
def main():
    directory=Path('release')
    files={}
    for path in directory.rglob('*'):
        if not path.is_file() or path.suffix in ('.pdb','.xml'):continue
        rel=path.relative_to(directory).as_posix()
        data=path.read_bytes()
        files[prefix+rel]=(data,0o755 if rel in ('saaross-pdf','createdump') else 0o644)
    for name in ['saaross-pdf','libcoreclr.so','libhostfxr.so','libSkiaSharp.so','libHarfBuzzSharp.so']:
        b=files[prefix+name][0]
        assert b[:6]==b'\x7fELF\x02\x01' and b[18:20]==b'\x3e\x00'
    assert prefix+'System.Security.Cryptography.Pkcs.dll' not in files
    assert prefix+'Logo.png' in files
    assert json.loads(files[prefix+'saaross-pdf.deps.json'][0])['runtimeTarget']['name'].endswith('/linux-x64')
    files['usr/bin/saaross-pdf']=(b'#!/bin/sh\nexec /usr/lib/saaross-pdf/saaross-pdf "$@"\n',0o755)
    files['usr/share/applications/saaross-pdf.desktop']=(Path('saaross-pdf.desktop').read_bytes(),0o644)
    files['usr/share/icons/hicolor/256x256/apps/saaross-pdf.png']=(Path('src/Logo.png').read_bytes(),0o644)
    for f in ('GPL-3.0.txt','Anleitung.html','Lizenzen.txt'):
        files[doc+f]=(Path(f).read_bytes(),0o644)
    files[doc+'copyright']=(b'SaarOSS PDF Editor\nCopyright 2026 Michael Nicola, saaross.de\nLicense: GPL-3.0-only\nSee GPL-3.0.txt and Lizenzen.txt in this directory.\n',0o644)
    installed=sum((len(d)+1023)//1024 for d,_ in files.values())
    control=f'''Package: saaross-pdf
Version: 1.1.0-1
Architecture: amd64
Section: graphics
Priority: optional
Maintainer: Michael Nicola (SaarOSS.de) <saaross-pdf@localhost.invalid>
Homepage: https://saaross.de/
Installed-Size: {installed}
Depends: libc6 (>= 2.35), libgcc-s1, libstdc++6, zlib1g, libssl3t64 | libssl3, libicu74 | libicu70 | libicu76 | libicu78, libx11-6, libice6, libsm6, libxext6, libxrender1, libxrandr2, libxi6, libxkbcommon0, libfontconfig1, libfreetype6, libgl1, libglib2.0-0t64 | libglib2.0-0, libcairo2, libpoppler-glib8t64 | libpoppler-glib8, fonts-dejavu-core, cups-client, sane-utils, tesseract-ocr, tesseract-ocr-deu, tesseract-ocr-eng
Description: SaarOSS PDF Editor for Linux Mint
 Local PDF reading, editing, redaction, encryption, OCR,
 printing, flatbed and automatic document feeder scanning. German and English interface.
'''
    checks=''.join(hashlib.md5(data,usedforsecurity=False).hexdigest()+'  '+name+'\n' for name,(data,mode) in sorted(files.items()))
    ctrl,body=io.BytesIO(),io.BytesIO()
    archive(ctrl,{'control':(control.encode(),0o644),'md5sums':(checks.encode(),0o644)})
    archive(body,files)
    deb([('debian-binary',b'2.0\n'),('control.tar.gz',ctrl.getvalue()),('data.tar.gz',body.getvalue())])
    print(product,len(files),'installed files,',installed,'KiB')
    print(hashlib.sha256(Path(product).read_bytes()).hexdigest())
if __name__=='__main__':main()
