"""Import the UI references added by Hollow-Knight commit 5c8b1e49."""
import hashlib
import json
import re
from pathlib import Path
import struct
import subprocess
import zlib

PROJECT = Path(__file__).resolve().parents[1]
SOURCE = Path('F:/Projects/AR-PJ/Hollow-Knight')
PREFIX = 'Hollow-Knight/Assets/UI/DesignReference/'
DEST = PROJECT / 'Assets/UIAssets/DesignReference'
INKSCAPE = 'F:/Program Files/Inkscape/bin/inkscape.com'
REPORT = PROJECT / 'Builds/Validation/UIImport-5c8b1e49'


def validate_png(path):
    data = path.read_bytes()
    assert data[:8] == b'\x89PNG\r\n\x1a\n', path
    offset = 8
    while offset < len(data):
        length = struct.unpack('>I', data[offset:offset + 4])[0]
        chunk = data[offset + 4:offset + 8 + length]
        crc = struct.unpack('>I', data[offset + 8 + length:offset + 12 + length])[0]
        assert zlib.crc32(chunk) & 0xffffffff == crc, path
        offset += length + 12
        if chunk[:4] == b'IEND':
            break
    width, height = struct.unpack('>II', data[16:24])
    assert width > 0 and height > 0
    return width, height


def configure_meta():
    """Configure Unity-generated texture metadata without changing GUIDs."""
    rows = json.loads((REPORT / 'manifest.json').read_text(encoding='utf-8'))
    report = []
    for row in rows:
        asset = PROJECT / row['asset']
        meta = Path(str(asset) + '.meta')
        text = meta.read_text(encoding='utf-8')
        guid = re.search(r'^guid: (\w+)$', text, re.M).group(1)
        size = max(2048, 1 << (max(row['width'], row['height']) - 1).bit_length())
        values = dict(enableMipMap=0, textureType=8, spriteMode=1,
                      alphaIsTransparency=1, nPOTScale=0, wrapU=1, wrapV=1,
                      maxTextureSize=size)
        for key, value in values.items():
            text, count = re.subn(r'(?m)^(\s*' + key + r':)\s*\d+\s*$',
                                  lambda m: m.group(1) + ' ' + str(value), text)
            assert count > 0, (meta, key)
        meta.write_text(text, encoding='utf-8')
        actual = meta.read_text(encoding='utf-8')
        assert re.search(r'^guid: (\w+)$', actual, re.M).group(1) == guid
        for key, value in values.items():
            assert re.search(r'(?m)^\s*' + key + ': ' + str(value) + r'$', actual), (meta, key)
        assert validate_png(asset) == (row['width'], row['height'])
        assert hashlib.sha256(asset.read_bytes()).hexdigest() == row['sha256']
        if row['converted']:
            assert asset.read_bytes()[25] == 6, 'Converted PNG must have RGBA channels'
        report.append(dict(asset=row['asset'], guid=guid, width=row['width'],
                           height=row['height'], png_valid=True, sprite_meta_valid=True))
    (REPORT / 'file-validation.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(f'Validated {len(report)} PNG assets and Sprite metadata; GUIDs preserved.')


def main():
    result = subprocess.run(
        ['git', '-c', 'core.quotepath=false', 'diff-tree', '--no-commit-id',
         '--name-only', '-r', '-z', '5c8b1e49'], cwd=SOURCE,
        capture_output=True, check=True)
    paths = [p for p in result.stdout.decode('utf-8').split('\0') if p]
    assert len(paths) == 23 and all(p.startswith(PREFIX) for p in paths)
    REPORT.mkdir(parents=True, exist_ok=True)
    records = []
    for index, relative in enumerate(paths):
        source = SOURCE / relative
        target = (DEST / relative[len(PREFIX):]).with_suffix('.png')
        if source.suffix.lower() == '.svg':
            staged = REPORT / f'converted-{index}.png'
            subprocess.run([INKSCAPE, str(source), '--export-type=png',
                            '--export-area-page', '--export-dpi=96',
                            '--export-background-opacity=0',
                            f'--export-filename={staged}'], check=True)
            payload = staged.read_bytes()
        else:
            assert source.suffix.lower() == '.png'
            payload = source.read_bytes()
        if target.exists() and target.read_bytes() != payload:
            raise RuntimeError(f'Existing asset differs; refusing overwrite: {target}')
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(payload)
        width, height = validate_png(target)
        records.append(dict(source=relative, asset=target.relative_to(PROJECT).as_posix(),
                            converted=source.suffix.lower() == '.svg', width=width,
                            height=height, sha256=hashlib.sha256(payload).hexdigest()))
    (REPORT / 'manifest.json').write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding='utf-8')
    (REPORT / 'asset-paths.txt').write_text('\n'.join(r['asset'] for r in records), encoding='utf-8')
    print(json.dumps(records, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
