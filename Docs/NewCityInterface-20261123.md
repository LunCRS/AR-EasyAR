# New UI integration

The UI is created by the existing `EasyARCityBridge` / `CityModeUI` flow in
`EasyAR_CityBuilder`. Start from `City_Onboarding` or the AR scene. On entering
the AR scene, select Build or Loot. Tap the mode heading to reopen the selector.

- The new bottom tabs call the existing QuickCollection mode switch.
- The backpack icon opens a scrollable view of the existing five inventory
  slots and overflow queue. Building thumbnails come from the installed prefabs.
  Close the page and use the existing scene backpack area to pinch and place.
- Trash opens a confirmation dialog. Only stored buildings can be discarded;
  base, city and dragging items are protected. Free slots are filled in FIFO
  order and the existing model Changed/save path persists the result.
- The detection badge displays `CityRecognitionController.FinalResultText`.
  `CaptureEnvironment` publishes it from the same snapshot used to generate
  buildings. Actual hit labels are deduplicated; invalid labels are ignored.
  No hits or camera interruptions produce explicit retry text. Live diagnostic
  Top 3 scores and fallback building pools are never shown as confirmed labels.
- Profile, community and collection progress use the additional artwork.
  Community artwork is marked as a design preview; online sharing is unchanged.

Artwork is in `Assets/Resources/CityInterface`. The original imported references
remain in `Assets/UIAssets/DesignReference`. `Tools/prepare_city_interface.py`
recreates runtime artwork copies, keeping their existing GUIDs.

Run `Tools > City Builder > Check New UI Integration` in Unity. This checks
core gameplay, inventory ownership/persistence, final recognition text, asset
loading and modal behavior, and writes rendered previews and `result.txt` under
`Builds/Validation/NewCityInterface`.

Editor checks use synthetic recognition inputs. Camera inference and hand
interaction still require an Android device check.
