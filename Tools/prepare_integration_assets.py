"""Copy only the companion model/labels and derive editable project-owned config seeds."""
import json, shutil, hashlib
from pathlib import Path
root=Path('.')
draft=json.loads(Path('Docs/Design/Buildings/ConfigurationDraft.json').read_text(encoding='utf-8-sig'))
source=Path(r'C:\Users\Administrator\xwechat_files\wxid_dxu5znh2i9mf22_e1e6\msg\file\2026-11\ARRecognition_ARTest_完整包(1)\Assets\StreamingAssets\Classifier')
destination=Path('Assets/StreamingAssets/Classifier/Profiles/companion72-v1')
destination.mkdir(parents=True,exist_ok=True)
for filename,key in [('model_unquant.tflite','modelSha256'),('labels.txt','labelsSha256')]:
    data=(source/filename).read_bytes()
    assert hashlib.sha256(data).hexdigest()==draft['recognitionProfile'][key]
    (destination/filename).write_bytes(data) # Deliberately do not copy source metas/GUIDs.
profile={'labels':[{'index':l['outputIndex'],'label':l['modelLabel'],'pool':l['poolId'] if l['enabled'] else '', 'threshold':l['scoreThreshold']} for l in draft['recognitionProfile']['labels']]}
path=Path('Assets/IndependentFeatures/Resources/CityBuilderRecognition/companion72.json')
path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(profile,ensure_ascii=False,indent=2),encoding='utf-8')
entries=[]
for entry in draft['catalog']['entries']:
    for variant in entry['variants']:
        entries.append({'buildingId':entry['buildingId'],'variantId':variant['variantId'],'displayName':entry['displayName'],
          'poolId':entry['poolId'] if entry['proposedPoolEligible'] else '', 'sourceGuid':variant['sourceGuid'],
          'output':variant['plannedOutputPath'],'flat':variant['normalizationProfileId']=='monument-flat-2x1x2-v1',
          'groundIds':[c['sourceGameObjectFileId'] for c in variant['explicitGroundCandidates']]})
path=Path('Assets/CityBuilder/Editor/BuildingNormalizationSeed.json');path.write_text(json.dumps({'entries':entries},ensure_ascii=False,indent=2),encoding='utf-8')
print('Prepared 72 labels, 13 pool mappings, 25 variants; copied model with verified SHA256.')
