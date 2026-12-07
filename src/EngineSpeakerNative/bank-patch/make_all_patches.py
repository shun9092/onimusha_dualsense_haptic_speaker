"""Bank-file restoration of PC speaker-tree actor mixers (PC -96 dB -> PS5 authored value).
Read-only on the game PAK; writes patched copies under bank-patch/natives/stm/sound/wwise/.
Each patch is a 4-byte float at the wwiser-verified pValue offset of the mixer's Volume prop;
the script refuses to write unless the bank ID, the mixer ID (just before the field) and the -96.0
original value all match. Banks whose file name is unknown are listed as skipped.
Verified 2026-12-07: hit_cmn mixer 682063928 patch -> user heard parry and guard on the speaker."""
import struct, hashlib, json, pathlib, sys

HERE = pathlib.Path(__file__).resolve().parent
import os
# Game folder: first argument or ONIMUSHA_GAME (developer tool; the installer uses worker assets-speaker-prepare).
GAME = sys.argv[1] if len(sys.argv) > 1 else os.environ.get('ONIMUSHA_GAME', '')
PAK = str(pathlib.Path(GAME) / 're_chunk_000.pak')
# bank name -> (bank id, pak offset, size); patch_001 holds none of these (checked 2026-12-07)
BANKS = {
    'hit_cmn':     (2766289963, 50613981194, 11691777),
    'gui_cmn':     (2985115557, 45731271257, 6008848),
    'pl000_shell': (2838948148, 50718802362, 2920488),
    'pl_cmn_efx':  (3620363016, 50625677019, 12279092),
}
# extra banks whose name is resolved later: name -> (id, offset, size)
EXTRA = json.loads((HERE / 'extra-banks.json').read_text()) if (HERE / 'extra-banks.json').exists() else {}
for k, v in EXTRA.items():
    BANKS[k] = tuple(v)
# mixer -> (bank key or bank id, pValue offset, PS5 dB)
MIXERS = [
    (682063928, 'hit_cmn', 11677807, -9.0),
    (842062784, 'pl000_shell', 2913922, -9.0),
    (886056753, 'pl_cmn_efx', 12267234, 0.0),
    (331185510, 1329031075, 407379, -12.0),
    (320429567, 1406839939, 100309, 0.0),
] + [(m, 'gui_cmn', o, 0.0) for m, o in [
    (10011683, 5981701), (29569214, 5981979), (150526390, 5983029), (381982106, 5985944),
    (462754064, 5986893), (503480809, 5987664), (524957368, 5988219), (662509329, 5990419),
    (796590060, 5991861), (800367967, 5992346), (810244990, 5992675), (856304220, 5993298),
    (864270230, 5993643), (890772323, 5994141), (898598473, 5994306), (930276788, 5995019),
    (971552932, 5996020), (991146567, 5996426)]]

from compression import zstd
PATCH_PAK = PAK + '.patch_001.pak'
# NOS002 dialogue (language -> patch_001 offset, compressed size); base PAK copies are superseded.
DIALOGUE = {'ja': (5022200110, 40959), 'en': (5021864957, 41071), 'fr': (5021948941, 41806),
            'de': (5022031938, 40414), 'es': (5022072352, 42709), 'it': (5022115061, 42361),
            'zhcn': (5021990747, 41191), 'ptbr': (5021906028, 42913), 'ru': (5022157422, 42688)}

def bank_key(ref):
    if isinstance(ref, str): return ref
    for k, v in BANKS.items():
        if v[0] == ref: return k
    return None

def main():
    assert GAME and pathlib.Path(PAK).exists(), 'usage: make_all_patches.py <game folder>'
    assert len(MIXERS) == 23
    out_dir = HERE / 'natives/stm/sound/wwise'; out_dir.mkdir(parents=True, exist_ok=True)
    groups, skipped = {}, []
    for mid, ref, off, ps5 in MIXERS:
        k = bank_key(ref)
        if k is None: skipped.append({'mixer': mid, 'bank_id': ref, 'reason': 'bank file name unknown'}); continue
        groups.setdefault(k, []).append((mid, off, ps5))
    record = {'banks': [], 'skipped': skipped}
    with open(PAK, 'rb') as f:
        for k, items in groups.items():
            bid, poff, size = BANKS[k]
            f.seek(poff); data = bytearray(f.read(size))
            assert data[:4] == b'BKHD' and struct.unpack_from('<I', data, 12)[0] == bid, k
            orig = hashlib.sha256(data).hexdigest()
            for mid, off, ps5 in items:
                assert struct.pack('<I', mid) in data[off - 64:off], (k, mid)
                assert struct.unpack_from('<f', data, off)[0] == -96.0, (k, mid)
                struct.pack_into('<f', data, off, ps5)
            name = f'{k}.sbnk.1.x64'
            (out_dir / name).write_bytes(data)
            record['banks'].append({'name': name, 'bank_id': bid, 'original_sha256': orig,
                                    'patched_sha256': hashlib.sha256(data).hexdigest(),
                                    'mixers': [{'id': m, 'offset': o, 'from_db': -96.0, 'to_db': p} for m, o, p in items]})
    # 24th mixer (2026-12-07): NOS002 dialogue speaker branch, localized banks, zstd in patch_001.
    # PS5 mixer 1045133293 has no Volume prop (0 dB); PC authors -96. pValue = ulID offset + 27.
    for lang, (poff, csize) in DIALOGUE.items():
        with open(PATCH_PAK, 'rb') as f:
            f.seek(poff); data = bytearray(zstd.decompress(f.read(csize)))
        assert data[:4] == b'BKHD' and struct.unpack_from('<I', data, 12)[0] == 272641176, lang
        orig = hashlib.sha256(data).hexdigest()
        idb = struct.pack('<I', 1045133293)
        hits = [i for i in range(5, len(data) - 4) if data[i:i + 4] == idb and data[i - 5] == 7]
        assert len(hits) == 1, (lang, hits)
        off = hits[0] + 27
        assert data[off - 3] == 2 and data[off - 2] == 0, lang          # cProps=2, first pID=Volume
        assert struct.unpack_from('<f', data, off)[0] == -96.0, lang
        struct.pack_into('<f', data, off, 0.0)
        name = f'nos002_00_20_dialogue.sbnk.1.x64.{lang}'
        (out_dir / name).write_bytes(data)
        record['banks'].append({'name': name, 'bank_id': 272641176, 'original_sha256': orig,
                                'patched_sha256': hashlib.sha256(data).hexdigest(),
                                'mixers': [{'id': 1045133293, 'offset': off, 'from_db': -96.0, 'to_db': 0.0}]})
    (HERE / 'all-patch-record.json').write_text(json.dumps(record, indent=2))
    print(json.dumps({'banks': [(b['name'], len(b['mixers'])) for b in record['banks']], 'skipped': skipped}))

if __name__ == '__main__':
    main()
