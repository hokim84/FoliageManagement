# Planting Day Map Tool

LLM과 MCP를 써서 자연어 프롬프트만으로 Unity 맵을 만들고 고치는 프로젝트입니다.
사람이 에디터에서 쓰는 맵 제작 기능을 같은 로직 그대로 MCP 명령(`map_*`)으로 제공합니다.

- Unity 6 (6000.6.9f1), URP 17.6
- 지형: Unity Terrain(높이맵)
- 맵 하나는 Unity 씬 하나로 저장합니다.

| 문서 | 내용 |
| --- | --- |
| [docs/map-tool-spec.md](docs/map-tool-spec.md) | 현재 설계와 동작 |
| [docs/game-framework.md](docs/game-framework.md) | 게임 프레임워크: GameWorld와 관리자, 플레이어·몬스터·포탑·아이템 |
| [docs/changelog.md](docs/changelog.md) | 변경 이력과 측정·검증 기록 |
| [docs/review-report.md](docs/review-report.md) | 2026-11-30 코드·UX 리뷰(당시 기준) |

## 구성

| 위치 | 내용 |
| --- | --- |
| `Assets/Scripts/MapTool/Runtime` | 맵 루트, 식생 레이어와 렌더러, 길, 네비게이션 그리드·프로필·A*, Nav Footprint, 지면 효과 |
| `Assets/Scripts/MapTool/Editor` | Map Workspace 창, Map Resource Manager, 지형·표면·배치·식생·길·네비게이션 저작 코드, MCP 명령 |
| `Assets/Scripts/MapTool/Tests` | Edit 모드 테스트(공용 픽스처 `MapTestMaps`) |
| `Assets/Scripts/Game` | 게임 프레임워크(`PWTA.Game`): `GameWorld`와 관리자(Character, Projectile, Monster, Turret, Item, Effect), 플레이어, 몬스터, 포탑, 총·탄·아이템·몬스터 데이터, 테스트 |
| `Assets/Map Resources` | 리소스 카탈로그, 리소스 프리팹과 Terrain Layer, 새 맵의 기본 표면(`Default Surfaces`) |
| `Assets/Art/Environment` | 환경 아트(나무, 바위, 식생). 카탈로그에 등록되어 있습니다. |
| `Assets/Maps` | 예제 맵(Mountain Stream Valley, Pine Forest Test)과 샘플 |

## 에디터 메뉴

모든 메뉴는 **Map Tool** 아래에 있습니다.

- **Map Workspace**: 새 맵 만들기와 다음 패널
  - 지형, 표면 페인팅, 지면 프리셋, 분위기
  - 프리팹 배치, 길
  - 식생: 지역 생성, 수동 심기·제외, 터레인 나무 굽기
  - 네비게이션: 굽기, 경로 확인, 플레이 테스터
- **Map Resource Manager**: 프리팹과 Terrain Layer를 분류·테마·기후·태그로 관리하는 카탈로그입니다.
- **Navigation Grid Overlay**: Scene 뷰에 네비게이션 그리드를 겹쳐 그립니다.
  - Scene 뷰의 "Navigation Grid" 패널에서 고르는 것: 프로필, 표시 모드(Blocking/Surface/Cost/Cover/Slope), 반경, 점유자 외곽선, 마우스 아래 칸 정보

## 주요 기능

- **지형과 표면**
  - 시드 기반 높이 생성 또는 RAW16 가져오기, 평탄화 영역
  - Terrain Layer 4개 페인팅과 경계 자연화
  - 지면 프리셋(마른 흙, 젖은 흙, 검은 뻘, 침수)과 분위기 프리셋
- **길**: 지형을 깎지 않는 스플라인 메시입니다. 식생 생성과 네비게이션이 길을 인식합니다.
- **프리팹 배치**: 팔레트 검색, 바닥 면적·경사·겹침 검사, 출입구 지정, 잠금을 지원합니다.
- **식생**: 같은 지역 규칙(시드, 밀도, 간격, 군락)으로 세 가지 방식 중 하나를 고릅니다.

  | 방식 | 쓰는 경우 |
  | --- | --- |
  | **레이어 인스턴스**(Output: Instanced) | 잔디처럼 많고 하나씩 고칠 필요가 없는 식생 |
  | **프리팹 오브젝트**(Output: PrefabObjects) | 하나씩 옮기거나 고쳐야 하는 나무. `Foliage Trees` 루트 아래에 생깁니다. |
  | **터레인 나무** | 배치가 끝난 뒤 위 두 방식을 구워 넣습니다. 그리기가 약 2배 빠릅니다. 되돌리기(Unbake)를 지원합니다. |

- **네비게이션**: 한 번 구운 그리드를 여러 이동체가 같이 씁니다. 각 이동체는 프로필로 정합니다(예: Character 반경 0.3 m, Vehicle 1.6 m).
  - 셀에 남는 것: 높이, 경사, 표면(길·진흙·물 등), 은신 밀도, 셀을 차지한 물체(나무·바위·건물 등)
  - 프로필마다 막는 물체 종류, 표면별 비용, 경사·단차 한계, 막힘 여유가 다릅니다.
  - 프리팹의 이동 불가 범위는 `Navigation Footprint` 컴포넌트로 직접 정하거나 자동으로 맞춥니다.
  - 어느 프로필도 막지 않는 낮은 물체는 기록하지 않습니다.
- **확인 도구**
  - `map_capture`: 탑뷰·원근 렌더와 높이·경사·표면·식생·네비게이션 분석 이미지
  - Scene 뷰 네비게이션 오버레이
  - Play 모드의 플레이 테스터: 캐릭터, 마우스 조준과 WASD 이동, Ctrl+클릭 경로 이동, R 장전, 충격파. 사격·몬스터·포탑·아이템은 게임 프레임워크가 맡습니다([docs/game-framework.md](docs/game-framework.md)).

## MCP 명령

`map_` 명령은 51개입니다. 전체 인수는 `unity command`로 확인합니다.

| 분류 | 명령 |
| --- | --- |
| 맵·조회·저장 | `map_create`, `map_open`, `map_inspect`, `map_sample_terrain`, `map_save` |
| 지형·표면 | `map_generate_heights`, `map_import_raw16`, `map_paint_surface`, `map_naturalize_surfaces`, `map_set_ground`, `map_import_ground_layer`, `map_enable_reflections` |
| 분위기·확인 | `map_set_atmosphere`, `map_capture` |
| 배치 | `map_set_palette`, `map_search_prefabs`, `map_preview_placement`, `map_place_prefab`, `map_move_prefab`, `map_lock_prefab`, `map_remove_prefab` |
| 길 | `map_add_road`, `map_edit_road`, `map_remove_road`, `map_rebuild_roads` |
| 식생 | `map_add_foliage_region`, `map_bake_foliage`, `map_plant_foliage`, `map_exclude_foliage`, `map_bake_terrain_trees`, `map_unbake_terrain_trees`, `map_import_terrain_trees` |
| 네비게이션 | `map_configure_navigation`, `map_set_navigation_surface`, `map_set_nav_footprint`, `map_add_navigation_mask`, `map_set_route_landmarks`, `map_bake_navigation`, `map_navigation_query`, `map_find_route`, `map_check_connections`, `map_add_play_tester` |
| 리소스·테마 | `map_search_resources`, `map_scan_resources`, `map_register_resource`, `map_inspect_resource`, `map_edit_resource`, `map_resource_themes`, `map_edit_resource_theme`, `map_preview_resource_theme`, `map_apply_resource_theme` |

## 리소스 등록

Map Resource Manager의 **+ Import folder**로 폴더를 스캔해 후보를 검토한 뒤 등록합니다. MCP에서는 `map_scan_resources`와 `map_register_resource`를 씁니다.

등록한 프리팹은 다음 정보를 가집니다.
- 분류(Tree, Grass, Prop, Building, Surface)
- 테마, 기후, 태그
- 배치 속성

## 최근 변경

- **2026-12-04 장전 쿨타이머**: 장전 중에는 조준선을 감추고 캐릭터 발밑에 원형 쿨타이머를 보여 줍니다(`GunSights`).
- **2026-12-04 커서 쪽 시야와 앞보기**: 카메라가 커서 쪽으로 시점을 밀되 캐릭터는 화면 가운데 1/3에 둡니다. 그 이상 당기면 방향과 상관없이 탑다운에서 앞을 보는 낮은 각도로 서서히 바뀝니다(`CameraFraming`).
- **2026-12-04 정적 상태 제거와 큰 클래스 나누기**: 식생 충격파·밀림이 씬마다 `FoliageEffects`에 있고, 네비게이션 오버레이는 Scene 뷰마다 자기 drawer로 그립니다. `MapCapture`, `MapNavigationGrid`, `MapObjectIndex`를 책임별 클래스로 나눴습니다(공개 API와 결과는 같음).
- **2026-12-03 HUD 지형 읽기 분리**: 발밑 경사·표면·길은 `GroundProbe`가 읽고, HUD는 보여 주기만 합니다.
- **2026-12-03 스스로 움직이는 객체와 캡슐화**: 총알(`Bullet`), 아이템(`Item`), 효과(`Debris`, `Flash`)가 자기 `Tick`과 상태 전이를 갖고, 관리자는 만들기·풀·세기만 합니다. 정의 에셋과 월드·포탑·몸체·카메라 설정은 private 직렬화 필드와 읽기 프로퍼티가 되었습니다.
- **2026-12-03 Player 분리와 대상 계약**: `Player`를 `GridMotor`·`RouteFollower`·`PlayerAim`·`StatusLine`과 명령 처리 컴포넌트로 나눴습니다. 포탑과 조준은 `Monster` 대신 `ITarget` 계약으로 대상을 찾습니다.
- **2026-12-03 차량 제거와 설계 지침**: 플레이어에서 차량 몸체를 뺐습니다. 객체지향 설계 지침을 [CLAUDE.md](CLAUDE.md)에 두었습니다.
- **2026-12-03 애니메이션 레이어와 탄창**: 캐릭터 Animator를 Locomotion(2D 블렌드 트리)과 Actions(상체: Fire·Reload) 레이어로 나눴습니다. 총에 탄창과 장전이 생겼습니다(R 장전, 리셋은 Backspace).
- **2026-12-03 게임 프레임워크**: 플레이 기능을 `PWTA.Game` 어셈블리로 옮기고, 씬마다 하나인 `GameWorld`가 종류별 관리자(Character, Projectile, Monster, Turret, Item, Effect)를 갖게 했습니다. 몬스터 드롭은 `MonsterDefinition`에 있습니다.
- **2026-12-02 정리**
  - 옛 네비게이션 호환 코드와 중복 명령(`map_navigation_image`, `map_set_fog`, `map_set_navigation_kind`)을 지웠습니다.
  - 네비게이션 색·경로 확인과 테스트 픽스처를 하나로 모았습니다.
  - 데모 씬을 지웠습니다.
- **2026-12-02 Nav Footprint**: 프리팹별 이동 불가 범위와 프로필별 막힘 여유(`clearanceMargin`)를 추가했습니다.
- **2026-12-02 디버그 오버레이**: Scene 뷰 네비게이션 오버레이를 추가했습니다.
- **2026-12-01 점유 레이어**: 네비게이션 점유 레이어와 프로필, 나무 프리팹 루트와 터레인 베이크를 추가했습니다.

전체 이력은 [docs/changelog.md](docs/changelog.md)에 있습니다.
