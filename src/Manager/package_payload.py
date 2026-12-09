from pathlib import Path
import hashlib,json,zipfile,argparse
root=Path(__file__).resolve().parents[2];manager=root/'work/Manager';package=root/'outputs/Onimusha-InGame-Test-v3.14'
parser=argparse.ArgumentParser();parser.add_argument('--worker-bin',type=Path,default=manager/'payload-bin');parser.add_argument('--package',type=Path,default=package);parser.add_argument('--output',type=Path,default=manager/'payload.zip');parser.add_argument('--defense',type=Path,default=root/'work/Onimusha-DualSense/distribution/defense_haptics.json');args=parser.parse_args();package=args.package
files={}
for f in args.worker_bin.iterdir():
 if f.is_file() and f.suffix!='.pdb':files['bin/'+f.name]=f
files['bin/libportaudio64bit.dll']=package/'bin/libportaudio64bit.dll'
files['bin/defense_haptics.json']=args.defense
spec=package/'bin/speaker_bank_patches.json'
files['bin/speaker_bank_patches.json']=spec if spec.exists() else root/'work/engine-speaker/bank-patch/speaker_bank_patches.json'  # install-time patch spec, no game data
ps5=package/'bin/ps5_haptics_spec.json'
files['bin/ps5_haptics_spec.json']=ps5 if ps5.exists() else root/'work/InGameV314/ps5_haptics_spec.json'  # PS5 send levels/IDs only, no game audio
assert (package/'native/OnimushaEngineSpeaker.dll').exists(),'engine speaker plugin missing'
for directory in ['data/user','probe','native']:
 for f in (package/directory).rglob('*'):
  if f.is_file():files[f.relative_to(package).as_posix()]=f
for name in ['user_profiles.json','sheathe_routes.json','native_haptics.json','trigger_profiles.json']:files['data/'+name]=package/'data'/name
for name in ['LICENSE','THIRD_PARTY_NOTICES.txt']:files[name]=package/name if (package/name).exists() else package.parent/name
config=json.loads((package/'config.json').read_text(encoding='utf-8-sig'));config.update(game='',original_mod='',auto_launch_game=False)
config_data=json.dumps(config,indent=2).encode('utf8');records=[dict(path=rel,sha256=hashlib.sha256(f.read_bytes()).hexdigest()) for rel,f in files.items()]+[dict(path='config.json',sha256=hashlib.sha256(config_data).hexdigest())]
with zipfile.ZipFile(args.output,'w',zipfile.ZIP_DEFLATED,compresslevel=6) as z:
 for rel,f in files.items():z.write(f,rel)
 z.writestr('config.json',config_data);z.writestr('payload-manifest.json',json.dumps(dict(version='3.26.1',files=records),indent=2))
print('Payload files',len(records),'ZIP bytes',args.output.stat().st_size)
