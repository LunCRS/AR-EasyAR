"""Import the user-authorized V7 art and 40-class delivery into existing locations.

Reference AR Foundation scripts, manifests and build callbacks are not installed.
Existing metadata is retained; incoming references are remapped to existing GUIDs.
"""
from pathlib import Path
import collections
import hashlib
import gzip
import io
import json
import re
import shutil
import tarfile
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[1]
SOURCE = Path('C:/Users/Administrator/xwechat_files/wxid_dxu5znh2i9mf22_e1e6/msg/file/2026-11')
BACKUP = ROOT / 'Backups/Update-20261130/BeforeImport'


def put(relative, data):
    target = ROOT / relative
    if target.exists() and target.read_bytes() == data:
        return
    if target.is_file():
        saved = BACKUP / relative
        if not saved.exists():
            saved.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(target, saved)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(data)


def meta(relative):
    p = ROOT / (relative + '.meta')
    if not p.exists():
        put(relative + '.meta', ('fileFormatVersion: 2\nguid: ' + uuid.uuid4().hex + '\n').encode())


def preserve_legacy_ten():
    """Keep the old ten-output fixtures used by historical recognition regression tests."""
    relative = 'Assets/StreamingAssets/Classifier/'
    archived = ROOT / relative / 'Profiles/legacy10-v1'
    if (archived / 'labels.txt').exists() and (archived / 'model_unquant.tflite').exists():
        assert len((archived / 'labels.txt').read_text('utf-8-sig').splitlines()) == 10
        return
    labels = BACKUP / relative / 'labels.txt'
    model = BACKUP / relative / 'model_unquant.tflite'
    if not labels.exists():
        labels, model = ROOT / relative / 'labels.txt', ROOT / relative / 'model_unquant.tflite'
    assert len(labels.read_text('utf-8-sig').splitlines()) == 10, 'Legacy ten-class fixture missing'
    for name, original in [('labels.txt', labels), ('model_unquant.tflite', model)]:
        target = relative + 'Profiles/legacy10-v1/' + name
        put(target, original.read_bytes())
        meta(target)


def main():
    report = {'art': [], 'models': {}}
    preserve_legacy_ten()
    with tarfile.open(fileobj=io.BytesIO(gzip.decompress((SOURCE / 'MonumentRenderV7(1).unitypackage').read_bytes())), mode='r:') as archive:
        members = {m.name: m for m in archive.getmembers()}
        entries = []
        remap = {}
        for name, member in members.items():
            if not name.endswith('/pathname'):
                continue
            prefix = name.rsplit('/', 1)[0]
            relative = archive.extractfile(member).read().decode('utf-8').strip()
            p = Path(relative)
            assert p.parts[0] == 'Assets' and '..' not in p.parts and not p.is_absolute(), relative
            metadata = archive.extractfile(members[prefix + '/asset.meta']).read()
            existing = ROOT / (relative + '.meta')
            if existing.exists():
                guid = lambda b: re.search(rb'(?m)^guid: (\w+)', b)[1]
                before, incoming = guid(existing.read_bytes()), guid(metadata)
                if before != incoming:
                    remap[incoming] = before
            data = archive.extractfile(members[prefix + '/asset']).read() if prefix + '/asset' in members else None
            entries.append((relative, data, metadata))
        entries.sort(key=lambda item: (item[1] is not None, len(Path(item[0]).parts)))
        for relative, data, metadata in entries:
            # The generic sample scene is unrelated to the city's art integration.
            if relative == 'Assets/Scenes/SampleScene.unity':
                continue
            changed = data is not None and (not (ROOT / relative).exists() or (ROOT / relative).read_bytes() != data)
            if data is None:
                marker = ROOT / relative
                if marker.is_file():
                    assert marker.stat().st_size == 0, relative
                    saved = BACKUP / relative
                    if not saved.exists():
                        saved.parent.mkdir(parents=True, exist_ok=True)
                        shutil.copy2(marker, saved)
                    marker.unlink()
                (ROOT / relative).mkdir(parents=True, exist_ok=True)
            else:
                for incoming, before in remap.items():
                    data = data.replace(incoming, before)
                put(relative, data)
            if not (ROOT / (relative + '.meta')).exists():
                put(relative + '.meta', metadata)
            if changed:
                report['art'].append(relative)

    # Replace the current main/texture pair in place; archived historical Profiles remain usable explicitly.
    with zipfile.ZipFile(SOURCE / 'JHYX_识别天气_40类_交付.zip') as archive:
        for filename in ['model_unquant.tflite', 'labels.txt', 'wenli.tflite', 'wenli_labels.txt']:
            name = next(n for n in archive.namelist() if n.endswith('/Assets/StreamingAssets/Classifier/' + filename))
            data = archive.read(name)
            relative = 'Assets/StreamingAssets/Classifier/' + filename
            put(relative, data)
            meta(relative)
            report['models'][filename] = hashlib.sha256(data).hexdigest()

    labels = (ROOT / 'Assets/StreamingAssets/Classifier/labels.txt').read_text('utf-8-sig').splitlines()
    pools = {
        'plants': '绿植 灌木丛 草地 细长草地', 'chairs': '座椅', 'wood': '桌', 'trees': '树 木桩',
        'flowers': '花', 'gray-floor': '地毯 室内地面 室内地面指示',
        'utility': '栏杆 管道 消防栓 井盖 路障 路牌 救生圈', 'stone': '石头 石礅',
        'stone-path': '石块地面 石头地面 水泥路', 'water': '水面',
        'indoor-props': '书架 台灯 售卖机 键盘 剪刀 旗子', 'vehicles': '交通工具',
        'sports': '健身器材', 'outdoor-props': '路灯 垃圾桶', 'storefront': '商铺',
    }
    mapping = {label: pool for pool, words in pools.items() for label in words.split()}
    assert len(labels) == 40 and len(mapping) == 36
    profile = dict(id='jhyx40-v1', modelFile='Classifier/model_unquant.tflite', labelsFile='Classifier/labels.txt',
                   inputRange=1, gridSize=1, intervalSeconds=.75,
                   labels=[dict(index=i, label=label, pool=mapping.get(label, ''), threshold=.5 if label == '水面' else .35)
                           for i, label in enumerate(labels)])
    relative = 'Assets/IndependentFeatures/Resources/CityBuilderRecognition/jhyx40.json'
    put(relative, (json.dumps(profile, ensure_ascii=False, indent=2) + '\n').encode())
    meta(relative)
    report['profile'] = profile
    out = ROOT / 'Docs/Validation/Update20261130-Import.json'
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print('Imported changed art assets:', len(report['art']), '; profile:', len(labels), 'classes /', len(pools), 'active pools')


if __name__ == '__main__':
    main()
