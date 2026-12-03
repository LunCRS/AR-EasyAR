"""Import the supplied V7 mapping without changing existing catalog slots or art.

Usage: python Tools/update_v7_building_mapping.py path/to/mapping.xlsx
Requires openpyxl for read-only Excel extraction. Generate wrappers in Unity with
Tools > City Builder > Buildings > Apply V7 Mapping and Validate afterwards.
"""
import argparse
import hashlib
import json
import re
from pathlib import Path

import openpyxl

ROOT = Path(__file__).resolve().parents[1]
SEED = ROOT / 'Assets/CityBuilder/Editor/BuildingNormalizationSeed.json'
PROFILE = ROOT / 'Assets/IndependentFeatures/Resources/CityBuilderRecognition/jhyx40.json'
MANIFEST = ROOT / 'Assets/CityBuilder/Editor/V7BuildingMapping.json'


def write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('workbook', type=Path)
    args = parser.parse_args()
    workbook = openpyxl.load_workbook(args.workbook, read_only=True, data_only=True)
    rows = list(workbook['映射表'].values)
    workbook.close()
    seed = json.loads(SEED.read_text(encoding='utf-8'))
    profile = json.loads(PROFILE.read_text(encoding='utf-8'))
    retained = [f'{e["buildingId"]}/{e["variantId"]}' for e in seed['entries']]
    if MANIFEST.exists():
        retained = json.loads(MANIFEST.read_text(encoding='utf-8'))['retainedStableIds']
    sources = {}
    for path in (ROOT / 'Assets/Scenes/MonumentCourtyards').rglob('*.prefab'):
        name = path.stem.removeprefix('Bld_').removesuffix('_01')
        guid = re.search(r'^guid: (\w+)$', Path(str(path) + '.meta').read_text(), re.M)[1]
        sources[name] = guid
    aliases = {'饭桌': '黄浅黄饭桌（尚科1楼）'}
    labels = []
    used_numbers = set()
    added = 0
    for row in rows:
        if len(row) < 3 or type(row[0]) is not int or not 0 <= row[0] < 40:
            continue
        index, label, candidates = row[:3]
        rule = profile['labels'][index]
        assert rule['index'] == index and rule['label'] == label, (index, label)
        assets = []
        for part in candidates.split('；'):
            match = re.fullmatch(r'(\d+)\s+(.+)', part.strip())
            if not match:
                assert candidates == '—', candidates
                continue
            number, name = int(match[1]), match[2]
            target = aliases.get(name, name)
            matches = [key for key in sources if key == target]
            if not matches:
                matches = [key for key in sources if key.split('（')[0] == target]
            if not matches:
                matches = [key for key in sources if key.startswith(target)]
            assert len(matches) == 1, (name, matches)
            assert number not in used_numbers, number
            used_numbers.add(number)
            assets.append(dict(number=number, name=name, sourceGuid=sources[matches[0]]))
        if label == '物质塔':
            rule['pool'] = 'utility'
        elif label == '跑道':
            rule['pool'] = 'track'
        assert bool(rule['pool']) == bool(assets), label
        templates = [e for e in seed['entries'] if label in e.get('recognitionLabels', [])]
        building_id = templates[0]['buildingId'] if templates else {
            '物质塔': 'jhyx40.tower', '跑道': 'jhyx40.track'
        }.get(label)
        for asset in assets:
            if any(e['sourceGuid'] == asset['sourceGuid'] for e in templates):
                continue
            assert building_id, label
            variant = f'v7-{asset["number"]:03}'
            seed['entries'].append(dict(
                buildingId=building_id, variantId=variant, displayName=f'{label} · {asset["name"]}',
                poolId=rule['pool'], poolIds=[rule['pool']], sourceGuid=asset['sourceGuid'],
                output=f'Assets/CityBuilder/Buildings/Normalized/{building_id}/{variant}.prefab',
                flat=False, autoFit=True, groundIds=[], recognitionLabels=[label]))
            added += 1
        labels.append(dict(index=index, label=label, pool=rule['pool'],
                           status=row[3], note=row[4], assets=assets))
    assert [r['index'] for r in labels] == list(range(40))
    assert used_numbers == set(range(1, 88)) - {41, 69, 76, 80}
    stable_ids = [f'{e["buildingId"]}/{e["variantId"]}' for e in seed['entries']]
    assert len(stable_ids) == len(set(stable_ids))
    assert stable_ids[:len(retained)] == retained
    # All checks complete before any project data is written.
    write_json(SEED, seed)
    write_json(PROFILE, profile)
    write_json(MANIFEST, dict(source=args.workbook.name,
        sha256=hashlib.sha256(args.workbook.read_bytes()).hexdigest(),
        retainedStableIds=retained, labels=labels))
    print(f'Imported 40 classes / {len(used_numbers)} V7 assets; added {added} wrappers; '
          f'catalog total {len(seed["entries"]) + 3}.')


if __name__ == '__main__':
    main()
