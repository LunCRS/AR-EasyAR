"""Publish only generated project-owned assets from the isolated Unity validation project."""
from pathlib import Path
import shutil, json, hashlib
source=Path('Library/CityRecognitionValidation')
assert 'PASS:' in (source/'Docs/Validation/PlaySmoke.txt').read_text()
assert (source/'Docs/Validation/IntegrationComplete.txt').exists()
copied=0
for relative in ['Assets/CityBuilder/Buildings/Normalized','Assets/CityBuilder/Resources/CityBuilderBuildings','Docs/Validation']:
    original=source/relative;output=Path(relative)
    shutil.copytree(original,output,dirs_exist_ok=True)
    if Path(str(original)+'.meta').exists():shutil.copy2(Path(str(original)+'.meta'),Path(str(output)+'.meta'))
for meta in (source/'Assets').rglob('*.meta'):
    target=Path('Assets')/meta.relative_to(source/'Assets')
    # New scripts/resources and their folders must keep the GUIDs used by generated prefabs.
    actual=target.with_suffix('')
    if actual.exists() and not target.exists():shutil.copy2(meta,target);copied+=1
settings=Path('Assets/CityBuilder/CityBuilderSettings.asset')
text=settings.read_text(encoding='utf-8-sig')
catalog=Path('Assets/CityBuilder/Resources/CityBuilderBuildings/Catalog.asset.meta')
guid=next(line.split(':',1)[1].strip() for line in catalog.read_text().splitlines() if line.startswith('guid:'))
if '  BuildingCatalog:' not in text:
    text=text.replace('  ResidentPrefabs:',f'  BuildingCatalog: {{fileID: 11400000, guid: {guid}, type: 2}}\n  ResidentPrefabs:',1)
    settings.write_text(text,encoding='utf-8')
baseline=json.loads(Path('Docs/Design/Buildings/protected-files-baseline.json').read_text(encoding='utf-8-sig'))
protected={p:h for p,h in baseline['files'].items() if p.startswith('Assets/MonumentRender/')}
changed=[p for p,h in protected.items() if not Path(p).exists() or hashlib.sha256(Path(p).read_bytes()).hexdigest()!=h]
assert not changed,changed
Path('Docs/Validation/ProtectedArt.json').write_text(json.dumps({'checked':len(protected),'changed':changed},indent=2),encoding='utf-8')
print('Published normalized catalog and 25 wrappers; new metas:',copied,'; protected art files unchanged:',len(protected))
