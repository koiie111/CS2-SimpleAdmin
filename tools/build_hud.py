"""Build local SimpleAdmin Panorama resources and a deterministic VPK. No install or publish."""
import argparse, hashlib, json, os, pathlib, shutil, struct, subprocess, sys, zlib

def digest(data): return hashlib.sha256(data).hexdigest()
def pack(files):
    groups={}; tree=bytearray(); blob=bytearray()
    for uri,data in sorted(files.items()):
        p=pathlib.PurePosixPath(uri); groups.setdefault(p.suffix[1:],{}).setdefault(str(p.parent),[]).append((p.stem,data))
    for ext,folders in sorted(groups.items()):
        tree+=ext.encode()+b'\0'
        for folder,entries in sorted(folders.items()):
            tree+=folder.encode()+b'\0'
            for name,data in entries:
                tree+=name.encode()+b'\0'+struct.pack('<IHHIIH',zlib.crc32(data)&0xffffffff,0,0x7fff,len(blob),len(data),0xffff);blob+=data
            tree+=b'\0'
        tree+=b'\0'
    tree+=b'\0'
    return struct.pack('<7I',0x55aa1234,2,len(tree),len(blob),0,0,0)+tree+blob

def verify(vpk, expected):
    magic,version,tsize,dsize,*_=struct.unpack_from('<7I',vpk)
    assert magic==0x55aa1234 and version==2 and len(vpk)==28+tsize+dsize
    pos=28; found={}
    def string():
        nonlocal pos
        end=vpk.index(b'\0',pos);s=vpk[pos:end].decode();pos=end+1;return s
    while (ext:=string()):
        while (folder:=string()):
            while (name:=string()):
                crc,preload,index,offset,size,term=struct.unpack_from('<IHHIIH',vpk,pos);pos+=18
                assert preload==0 and index==0x7fff and term==0xffff
                data=vpk[28+tsize+offset:28+tsize+offset+size];assert zlib.crc32(data)&0xffffffff==crc
                found[f'{folder}/{name}.{ext}']=data
    assert pos==28+tsize and found==expected

def main():
    ap=argparse.ArgumentParser();ap.add_argument('--compiler',required=True);ap.add_argument('--stage',required=True);ap.add_argument('--validator',help='Optional external Panorama whitelist validator');args=ap.parse_args()
    repo=pathlib.Path(__file__).resolve().parents[1];stage=pathlib.Path(args.stage).resolve();compiler=pathlib.Path(args.compiler).resolve()
    if not compiler.is_file(): raise SystemExit('Missing resourcecompiler')
    if stage.exists() and any(stage.iterdir()): raise SystemExit('Stage must be new or empty; refusing overwrite')
    sources=sorted(p for p in (repo/'addon').rglob('*') if p.suffix in ('.xml','.css'))
    # The compiler maps content to game relative to -game, not the input's drive.
    gameinfo=stage/'game/csgo/gameinfo.gi';gameinfo.parent.mkdir(parents=True,exist_ok=True)
    basegame=compiler.parents[2]/'csgo'
    shutil.copytree(basegame/'bin',gameinfo.parent/'bin')
    core=stage/'game/core';core.mkdir(parents=True,exist_ok=True)
    for resource in (compiler.parents[2]/'core').glob('*.vpk'):
        try: os.link(resource,core/resource.name)
        except OSError: shutil.copy2(resource,core/resource.name)
    for resource in basegame.glob('*.vpk'):
        try: os.link(resource,gameinfo.parent/resource.name)
        except OSError: shutil.copy2(resource,gameinfo.parent/resource.name)
    gameinfo.write_text('"GameInfo" { "game" "SimpleAdmin isolated compile" "FileSystem" { "SteamAppId" "730" "SearchPaths" { "Game" "csgo" "Game" "core" "AddonRoot" "csgo_addons" } } }',encoding='utf8')
    content=stage/'content/csgo_addons/simpleadmin_hud';game=stage/'game/csgo_addons/simpleadmin_hud';game.mkdir(parents=True)
    import xml.etree.ElementTree as ET
    for source in sources:
        if source.suffix == '.xml': ET.parse(source)
    if args.validator: subprocess.run([sys.executable,args.validator,str(repo/'addon')],check=True)
    records=[];files={}
    with (stage/'compile.log').open('w',encoding='utf8') as log:
        for source in sources:
            uri=source.relative_to(repo/'addon');target=content/uri;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source,target)
        for source in sources:
            uri=source.relative_to(repo/'addon');compiled=uri.with_suffix({'.xml':'.vxml_c','.css':'.vcss_c'}[source.suffix])
            subprocess.run([str(compiler),'-game',str(gameinfo.parent),'-i',str(content/uri),'-f'],stdout=log,stderr=subprocess.STDOUT,check=True,cwd=compiler.parent)
            output=game/compiled
            if not output.is_file() or not output.stat().st_size: raise SystemExit(f'Missing fresh output: {output}')
            files[compiled.as_posix()]=output.read_bytes();records.append(dict(source=uri.as_posix(),source_sha256=digest(source.read_bytes()),source_lf_sha256=digest(source.read_bytes().replace(b"\r\n",b"\n")),compiled=compiled.as_posix(),compiled_sha256=digest(output.read_bytes()),bytes=output.stat().st_size))
    package=pack(files);verify(package,files);vpk=stage/'simpleadmin_hud_dir.vpk';vpk.write_bytes(package)
    evidence=dict(files=records,vpk=str(vpk),vpk_sha256=digest(package),vpk_bytes=len(package),roundtrip_verified=True,retail_delivery_verified=False)
    (stage/'manifest.json').write_text(json.dumps(evidence,indent=2),encoding='utf8');print(json.dumps(evidence,indent=2))
if __name__=='__main__':main()
