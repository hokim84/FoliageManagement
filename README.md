# Planting Day Map Tool

LLM과 MCP로 자연어 프롬프트만으로 Unity 맵을 만들고 수정하는 프로젝트입니다.
사람이 에디터에서 하는 맵 제작 기능을 같은 로직으로 MCP 명령(`map_*`)에 노출합니다.

- Unity 6 (6000.6.9f1), URP 17.6
- 지형은 Unity Terrain(높이맵 기반)을 사용합니다.
- 맵 하나는 Unity 씬 하나로 저장합니다.

설계와 결정 사항은 [docs/map-tool-spec.md](docs/map-tool-spec.md)에, 코드·UX 리뷰는 [docs/review-report.md](docs/review-report.md)에 있습니다.

## 구성

| 위치 | 내용 |
| --- | --- |
| `Assets/Scripts/MapTool/Runtime` | 맵 루트, 식생 레이어와 GPU 인스턴싱 렌더러, 길(Road), 이동 그리드와 A*, 플레이 테스터, 커스텀 지형 셰이더 |
| `Assets/Scripts/MapTool/Editor` | Map Workspace 창, Map Resource Manager, 지형·표면·식생·길·내비게이션 저작 코드, MCP 명령(`map_*`) |
| `Assets/Scripts/MapTool/Tests` | Edit 모드 테스트 |
| `Assets/Map Resources` | 공용 리소스 카탈로그(`Map Resource Catalog.asset`)와 리소스 프리팹, Terrain Layer |
| `Assets/Art/Environment` | 환경 아트(나무, 바위, 식생). 카탈로그에 등록되어 있습니다. |
| `Assets/Maps` | 예제와 테스트 맵 |

## 에디터 메뉴

메뉴는 **Playwith → TA → Map Tool** 아래에 있습니다.

- **Map Workspace**: 새 맵 생성, 지형, 표면 페인팅, 프리팹 배치, 식생 규칙, 길, 내비게이션, 저장
- **Map Resource Manager**: 프리팹과 Terrain Layer를 분류·테마·기후·태그로 관리하는 카탈로그
- **Open Terrain Surface Test**: 표면과 바퀴자국 검증 씬

## MCP 명령

`map_` 접두어 명령이 47개 있습니다. 대표 예는 다음과 같습니다.

- 리소스: `map_search_resources`, `map_scan_resources`, `map_register_resource`, `map_inspect_resource`, `map_edit_resource`
- 테마: `map_resource_themes`, `map_edit_resource_theme`, `map_preview_resource_theme`, `map_apply_resource_theme`
- 식생: `map_add_foliage_region`, `map_bake_foliage`, `map_plant_foliage`, `map_exclude_foliage`

전체 목록과 인수는 `unity command`로 확인합니다. 명령별 동작과 검증 기록은 설계 문서에 있습니다.

## 리소스 등록

`Map Resource Manager`의 **+ Import folder**로 폴더를 스캔해 후보를 검토한 뒤 등록하거나, MCP의 `map_scan_resources`와 `map_register_resource`를 사용합니다. 등록한 프리팹은 분류(Tree, Grass, Prop, Building, Surface), 테마, 기후, 태그와 배치 속성을 가집니다.

## 변경 이력

- 2026-12-01: 충격파 반응을 식생 종류별로 나눴습니다. `BotD/Lit`의 `Shock Amplitude`(기울기), `Shock Damping`(클수록 빨리 가라앉음), `Shock Frequency Scale`(클수록 빨리 흔들림) 세 값을 머티리얼마다 따로 조절합니다. 나무는 1/1/1(무겁고 느림), 관목 1.25/1.6/1.4, 고사리·야생화 1.5/2.0/1.7, 풀 1.8/2.6/2.2로 설정했고(바람 모드가 켜진 머티리얼 68개), 풀은 크게 기울었다가 2~3초 안에 가라앉습니다. 새 머티리얼은 기본값 1이라 직접 맞춰야 합니다.
- 2026-12-01: 식생이 충격파에 반응합니다. 플레이 테스터에서 마우스 가운데 버튼이나 F 키를 누르면 커서가 가리키는 지면에서 충격파가 퍼집니다. 파면이 닿는 순간 나무와 덤불, 풀이 폭발 반대쪽으로 기울었다가 되튕기며 잦아듭니다. 코드에서는 `FoliageShockwave.Trigger(위치, 세기, 반경, 속도)`로 부를 수 있고 동시에 4개까지 쓸 수 있습니다. 셰이더는 `BotD_Wind_ShaderGraph.cginc`의 줄기·가지·잎 단계 각각에 충격파를 더하므로 `WindControl`이 없는 맵에서도 동작합니다. 바람 모드가 꺼진 바위와 멀리 있는 빌보드(LOD3)는 반응하지 않습니다. 세기는 `MapPlayTester`의 `Shock Strength` 등으로 조절하고, 단계별 최대 각도는 셰이더의 `SHOCK_ANGLE_*` 값입니다.
- 2026-12-01: `BotD/Lit`에 HDRP 시절 잎 표현을 되살렸습니다. 잎이 어둡던 원인은 HDRP의 양면 렌더링과 투과(Translucent)가 URP로 옮겨지지 않은 것입니다. 특히 Pine_002는 잎 노멀이 모두 아래를 향해 투과 없이는 검게 나왔습니다. 잎 머티리얼 44개는 `Cull Off`, 48개는 `Transmission`을 켰습니다. 뒷면 노멀 처리(`Back Face Normal Mode`: Flip/Mirror/None)는 HDRP 값을 그대로 씁니다. 투과 세기는 `Transmission Strength`(기본 0.75)와 `Transmission Color`로 조절합니다.
- 2026-12-01: BotD 셰이더 그래프 3종(`BotD_Graph_Lit`, `_Lit_Tessellation`, `_Lit_TranslucentAlphaCutoff`)을 직접 작성한 셰이더 `BotD/Lit`(`Assets/Shaders/BotD/BotD_Lit.shader`, `BotD_LitInput.hlsl`, `BotD_LitPasses.hlsl`)로 바꾸고, 이를 쓰던 머티리얼 124개를 옮겼습니다. 속성과 키워드 이름이 같아 머티리얼 값은 그대로이고, 캡처 비교로 기존과 같은 결과임을 확인했습니다. 잎·풀처럼 알파를 자르는 머티리얼은 `Alpha Clip`과 `Alpha To Mask`를 켭니다. 그래프 파일은 참고용으로 남아 있고 더 이상 쓰이지 않습니다. `.hlsl`을 고친 뒤에는 그 파일과 `.shader`를 강제 재임포트해야 반영됩니다.
- 2026-11-30: 기존 식생 시스템(FoliageEngine, Grass Builder와 Foliage Day)과 이를 쓰던 씬(`Black Mire`, `Hollow Acres`, `Rainy Dusk Homestead`, `AssetLibrary`)을 제거했습니다. 식생은 MapTool의 `MapFoliageLayer`와 `MapFoliageRenderer`, 나무는 Unity Terrain을 사용합니다. 제거한 파일의 사본은 프로젝트 밖의 `_Backup_FoliageEngine_Removal` 폴더에 있습니다.
