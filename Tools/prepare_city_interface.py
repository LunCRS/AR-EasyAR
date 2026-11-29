"""Stage the new UI artwork in Resources using stable, descriptive names."""
from pathlib import Path
import json
import re
import uuid

root = Path(__file__).resolve().parents[1]
source = root / 'Assets/UIAssets/DesignReference'
dest = root / 'Assets/Resources/CityInterface'
mapping = {
    'achievement': '新的社区、个人主页、成就页面UI/Group 457.png',
    'community_creation': '新的社区、个人主页、成就页面UI/Group 547.png',
    'others_creations': '新的社区、个人主页、成就页面UI/others’ creations.png',
    'profile_icon': '新的社区、个人主页、成就页面UI/ren 1.png',
    'world_icon': '新的社区、个人主页、成就页面UI/xingqiu 1.png',
    'detection_empty': '检测标签UI/Group 544.png',
    'detection_hit': '检测标签UI/Group 545.png',
    'build_title': '模式切换UI/Build.png',
    'build_tab': '模式切换UI/Group 539.png',
    'loot_tab': '模式切换UI/Group 540.png',
    'loot_title': '模式切换UI/Loot.png',
    'mode_track': '模式切换UI/Rectangle 2094.png',
    'inventory_glyph': '物品栏UI/Group 532.png',
    'inventory_button': '物品栏UI/Group 546.png',
    'close': '物品栏页面/Group 416.png',
    'inventory_card': '物品栏页面/Rectangle 2105.png',
    'backpack_title': '物品栏页面/backpack.png',
    'backpack_background': '物品栏页面/iPhone 17 - 203.png',
    'discard': '物品栏页面/shanchu 1.png',
    'choose_loot': '选择模式界面/Group 541.png',
    'choose_build': '选择模式界面/Group 543.png',
    'choose_background': '选择模式界面/Rectangle 2101.png',
    'choose_title': '选择模式界面/Select your preferred mode.png',
}
dest.mkdir(parents=True, exist_ok=True)
for name, relative in mapping.items():
    original = source / relative
    target = dest / (name + '.png')
    target.write_bytes(original.read_bytes())
    meta = Path(str(target) + '.meta')
    if not meta.exists():
        text = Path(str(original) + '.meta').read_text(encoding='utf-8')
        text = re.sub(r'(?m)^guid: \w+', 'guid: ' + uuid.uuid4().hex, text)
        text = re.sub(r'(?m)^(\s*spriteID:) \w+', lambda m: m.group(1) + ' ' + uuid.uuid4().hex, text)
        meta.write_text(text, encoding='utf-8')
(root / 'Builds/Validation/UIImport-5c8b1e49/runtime-assets.json').write_text(
    json.dumps(mapping, ensure_ascii=False, indent=2), encoding='utf-8')
print(f'Staged {len(mapping)} runtime sprites.')
