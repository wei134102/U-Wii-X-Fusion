from pathlib import Path
import json
import sys
root=Path(sys.argv[1]).resolve()
f=root/'fixtures'
f.mkdir(parents=True,exist_ok=True)
(root/'CONFIG').mkdir(exist_ok=True)
settings=root/'CONFIG/settings.json'
if settings.exists():
    raise SystemExit('Use a fresh test output directory (do not overwrite settings).')
settings.write_text(json.dumps({'AutoUpdate':False,'CheckDevices':False,'UseEnglish':True}),encoding='utf-8')
def file(p,b):
    p=f/p; p.parent.mkdir(parents=True,exist_ok=True); p.write_bytes(b)
wb=bytearray(1024); wb[0x200:0x206]=b'ZZW001'; file('wii/wbfs/ZZW001.wbfs',wb); file('wii/wbfs/ZZW001.wbf1',bytes(333))
for name,size in [('game.iso',1024),('disc2.iso',2048)]:
    b=bytearray(size); b[:6]=b'ZZG001'; b[0x1c:0x20]=bytes.fromhex('c2339f3d'); b[0x20:0x29]=b'Test Game'; file('wii/ngc/'+name,b)
file('wii/ngc/sys/test.bin',bytes(123))
for n,t in [('base',0),('dlc',12),('update',14)]:
    b=bytearray(512); b[0x18c:0x194]=bytes.fromhex('000500'+f'{t:02x}'+'abcdef12'); file('wiiu/'+n+'/title.tmd',b); file('wiiu/'+n+'/data.app',bytes(300))
file('wiiu/fixture.wud',bytes(321)); file('xbox/XYZTEST.iso',bytes(232)); file('xbox/AA/default.xex',bytes(123)); file('xbox/BB/default.xex',bytes(321))
