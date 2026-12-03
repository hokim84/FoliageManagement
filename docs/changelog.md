# 변경 이력

새 항목이 위에 옵니다. 현재 동작은 [map-tool-spec.md](map-tool-spec.md)에 정리되어 있고, 이 문서는 바뀐 내용과 당시의 측정·검증 기록을 남깁니다.

## 2026-12-03: 플레이 테스터 사격과 테스트 적

- **조작 변경**
  - 캐릭터는 마우스 커서 쪽을 바라보고, WASD는 카메라 기준으로 움직인다(W 화면 안쪽). 바라보는 방향과 반대로 걸으면 0.75배 속도다.
  - 왼쪽 클릭은 사격이다. 누르고 있으면 연사한다. 허공을 겨누면 커서 위치를 3D로 바꾼 방향으로 쏜다.
  - A* 경로 이동은 Ctrl+왼쪽 클릭으로 옮겼다.
- **사격**: `MapPlayTesterCombat`이 총알, 적, 착탄 불꽃, 파편, 부활을 맡는다.
  - 총알은 레이캐스트로 이동한다.
  - 빗나간 총알은 근처 적을 놀라게 하고 식생에 작은 충격파를 낸다.
- **총알 표현**
  - HDR emission 머티리얼과 가산 혼합 트레일을 넣었다.
  - 맞은 뒤에도 트레일이 다 사라질 때까지 남긴다.
  - 플레이 테스터 카메라의 포스트 프로세싱을 켜서 블룸이 보이게 했다. 런타임 asmdef에 URP를 참조로 추가했다.
- **쏘기 충격파**: 총알 한 발마다 쏘는 사람의 위치에서 가운데 클릭과 같은 충격파를 시작한다. 셰이더와 `FoliageShockwave`는 바꾸지 않았다(동시 4개). 착탄 충격파는 0.25초에 한 번만 시작한다.
- **포탑**: `MapTestTurret`을 추가했다. Hillside의 집 동쪽에 "House Turret"을 놓고 씬을 저장했다.
  - 50 m 안에서 보이는 가장 가까운 적을 고르고, 앞질러 겨눠 0.3초마다 쏜다.
  - `MapPlayTesterCombat.Fire`가 쏜 쪽을 받고, 처치 이벤트 `EnemyKilled`를 낸다. `MapTestEnemy.Velocity`를 추가했다.
  - 처음에는 머리 높이가 1.2 m였는데, 집이 언덕 위에 있어 비탈 아래 적이 지형에 가렸다. 받침대를 세워 머리를 4.2 m로 올렸다.
  - 검증: `MapTestTurretTests` 4개가 통과했다. 맵 없이 빈 씬에서 돈다.
  - Hillside Play 6초: 11발 중 3발 명중. 맞은 적이 포탑 반대쪽으로 달아나 50 m를 벗어나서 처치는 없었다.
- **적**: `MapTestEnemy`는 단순 도형이다. Character 프로필 그리드 안에서 무작위로 걷는다.
  - 맞으면 번쩍이고 찌그러지며, 밀려난 뒤 달아난다.
  - 체력이 줄수록 어두워진다. 죽으면 흩어지고 3초 뒤 되살아난다.
- **검증**
  - `MapPlayTesterCombatTests` 3개(생성 위치와 배회 중 열린 칸 유지, 명중·넉백·도주·처치·부활, 근처 빗나감에 도주)와 기존 플레이 테스터 테스트 2개가 통과한다.
  - Hillside Play 모드에서 8마리가 모두 열린 칸에 생기고, 가장 가까운 적에게 쏜 총알이 명중했다(체력 4→3, 도주).

## 2026-12-03: 연결 구역과 프로필 미리 준비

- **결정**: NavMesh 전환은 하지 않는다. 그리드 A*를 유지하고, 미리 계산해 런타임 비용을 줄일 곳을 측정했다(Hillside 256²칸).
  - 뷰 생성 31~38 ms/프로필(물체 찍기 11~15 ms, 이동 마스크 18 ms), A* 1.8~14 ms, 닿지 않는 목적지 A* 15.3 ms, `Smooth` 0.5~1.9 ms, `CanTraverse`·`SampleHeight`는 µs 단위
  - 뷰 자체는 굽지 않고, 연결 구역만 굽기로 했다.
- **연결 구역**: 프로필별로 서로 오갈 수 있는 열린 칸의 번호. 움직이는 물체는 무시한다.
  - 굽기 때 그리드 에셋에 저장하고(칸당 2바이트), 설정이 다르거나 물체 상태가 바뀌면 런타임에 다시 채운다(약 5 ms).
  - `TryFindPath`는 다른 구역이면 바로 거절한다. Hillside Vehicle(33구역)에서 닿지 않는 목적지 질의가 15.3 ms → 0.001 ms.
  - API: `AreaAt`, `AreConnected`, `AreaSize`, `AreasFromBake`, `GetLabelledView`, `TryFindOpenCell(…, reachableFrom)`
  - 플레이 테스터는 닿을 수 없는 구역을 누르면 4 m 안의 같은 구역 칸으로 간다.
  - `map_capture`의 도달 영역을 구역 번호로 바꿨다. Hillside 지표가 같았다(Vehicle 도달 98.31%, Character 100%).
  - `map_bake_navigation`은 `areas`, `largestAreaPercent`, `areasBaked`를, `map_navigation_query`는 `area`, `areaSize`를 돌려준다.
  - 그리드 버전은 그대로다. 번호가 없는 그리드는 런타임에 채운다.
- **프로필 미리 준비**: `MapNavigation.PreloadProfiles(names)`(씬 로드 전 요청), 인스펙터 `preloadProfiles`, `Prepare(names)`. Play 시작 Awake에서 필요한 프로필의 뷰와 구역만 만든다. 플레이 테스터는 Character·Vehicle을 준비한다(Hillside 약 72 ms).
- **테스트**: `MapNavAreaTests` 5개를 추가했다. 네비게이션 관련 36개가 통과한다.

## 2026-12-02: 맵 오브젝트 색인

- **목적**: 상호작용할 수 있는 맵 물체를 길찾기 방식과 상관없이 데이터로 접근한다. 나중에 NavMesh로 바꿔도 터레인 나무·레이어 인스턴스처럼 GameObject가 없는 물체의 정체가 남는다.
- **새 데이터 층**
  - `MapObjectIndex` 에셋(`<씬 이름> Objects.asset`): 물체 레코드(출처 키, 종류, 위치, yaw, 출입구, 외곽 부품), 4 m 버킷 공간 색인, 런타임 상태(`SetActive`, `SetBlocks`), 움직이는 물체(`INaviActor`)
  - `MapObjectRoot`(맵 루트 컴포넌트): id → 씬 오브젝트 연결(`Resolve`). Play 시작·끝에 런타임 상태를 지운다.
  - 막는 프로필이 없는 물체(낮은 돌, Passable 프리팹)도 외곽 없이 레코드로 남는다.
- **그리드 변경**
  - 점유자 표와 칸 색인을 그리드에서 빼고 색인 에셋을 참조한다. 뷰는 `terrainReasons`에서 시작해 색인의 활성 부품과 움직이는 물체를 찍는다.
  - 색인 `Changed`마다 그 영역만 다시 계산한다. 움직임, 벌목, 문 열림이 같은 경로다.
  - 그리드 버전 3. 이전 그리드는 다시 구워야 한다.
  - 제거: 그리드의 `GetOccupants*`, `TryFindNearest`, `ObjectOf`, `ObjectCount`, `OccupantCount`, 액터 API(→ `grid.Objects`), `MapNavigation.ResolveOccupant`·`occupantObjects`(→ `MapObjectRoot.Resolve`), `ActorVersion`(→ `ObjectsVersion`/`Objects.Version`)
  - `MapNavOccupantCollector` → `MapObjectCollector`
- **CLI**: 새 `map_object_query`. `map_bake_navigation`은 `objectsAsset`, `objects`를 돌려준다. `map_navigation_query`의 주변 목록은 색인 레코드다.
- **검증**
  - Hillside를 다시 구워 Character·Vehicle 뷰의 막힘, 이동 마스크, 비용을 바꾸기 전 그리드와 비교했다. 모두 같았다(물체 422개).
  - 서쪽 숲 가장자리 (14, 62) 반경 6 m의 나무 10그루를 `SetActive(false)` 하자 Vehicle 걷기 가능 비율이 65.21% → 65.42%, 도달 가능 비율이 98.31% → 98.47%가 되었다. 갇혀 있던 칸 두 곳이 이어졌다.
  - `MapObjectIndexTests` 3개를 추가했다. 네비게이션, 플레이 테스터, 명령, 길 테스트까지 31개가 통과한다.
  - `MapCaptureTests`는 이번에 돌리다 d3d12 GPU 장치 오류로 에디터가 꺼져 결과가 없다.

## 2026-12-02: 네비게이션 동적 점유자

- **목적**: 움직이는 물체를 실시간으로 네비게이션 그리드에 반영한다. 굽기 결과는 바꾸지 않는다.
- **API**
  - `INaviActor` 인터페이스(종류, 모양, 반폭, 높이, 위치, yaw)
  - `UpdatePosition`, `RemoveActor`, `IgnoreActor`, `ActorVersion`, `GetActorsInRadius`
  - 파괴된 Unity 오브젝트는 다음 질의나 갱신 때 자동으로 빠진다.
- **`MapNavActor`** 컴포넌트: Play 중 ¼칸 이동이나 5° 회전마다 갱신한다. OnDisable(파괴 포함)에서 그리드에서 뺀다.
- **구현**
  - 뷰가 굽기 막힘(`bakedReasons`)을 따로 갖는다. 갱신은 예전·새 외곽 주변 칸만 다시 찍는다.
  - 이동 마스크 계산을 칸 단위 `ComputeSteps`로 바꿔 전체 생성과 부분 갱신이 같은 코드를 쓴다. Hillside 그리드에서 예전 방식과 65,536칸 모두 같았다.
  - 새 막힘 이유 `NavigationBlock.Actor`, 출처 `MapNavSource.Actor`
- **표시와 테스터**
  - 디버그 오버레이에 호박색으로 나온다.
  - 플레이 테스터는 남은 경로가 막히면 경로를 다시 짠다.
- **성능**: Hillside에서 갱신 한 번은 뷰 2개 기준 약 0.18 ms다. 뷰 전체 생성은 37 ms다.
- **테스트**: `MapNavActorTests` 5개를 추가했다. 기존 네비게이션·플레이 테스터 테스트 21개도 통과한다.
  - 다룬 경우: 프로필별 막힘, 이동, 겹침, 부분 갱신 = 새로 만든 뷰, 단차·종류, 무시 범위, 제거·파괴, 우회 경로

## 2026-12-02: 캐릭터에 반응하는 풀

- **동작**
  - `FoliageInteractor`가 붙은 오브젝트(캐릭터, 차량)와 지나온 경로 주변의 풀이 거리에 따라 점점 기웁니다.
    - 바깥쪽 기울기는 경로 중심선에서 0, 반경의 40%에서 최대, 반경 끝에서 0입니다.
    - 중심선 근처의 풀은 진행 방향으로 눕습니다.
  - 지나간 자리는 약 1.2초에 걸쳐 다시 섭니다. 처음엔 버티다가 부드럽게 일어납니다(smoothstep).
  - 플레이 테스터의 몸체에는 자동으로 붙습니다. 캐릭터는 반경 1.5 m·세기 1, 차량은 반경 2.4 m·세기 1.3입니다.
- **구현**
  - `GetFoliagePush`가 연속 벡터장을 만듭니다. 각 슬롯은 점이 아니라 경로 선분(A→B)입니다.
    - 상호작용체마다 "마지막 흔적 끝 → 현재 위치" 선분이 하나 있고, 반경의 0.6배만큼 움직이면 그 선분이 흔적으로 남아 사라집니다.
    - 겹치는 선분은 가장 강한 하나보다 커지지 않게 합칩니다.
  - 밀어내기 기울기는 충격파와 따로 계산합니다(`FoliagePushQuat`). 포화 없이 세기에 비례하고, 최대 2 rad × 정점 거리 계수입니다.
  - 눌린 풀은 잎 떨림이 최대 60% 줄어듭니다. 충격파의 잎 떨림 증폭은 밀어내기에 걸리지 않습니다.
  - 전역 슬롯은 16개입니다. 살아 있는 선분과 흔적 선분이 같이 씁니다.
    - 빠르게 움직이면 흔적 선분이 길어집니다(속도 × 회복 시간 ÷ 상호작용체당 슬롯 수). 그래서 흔적이 슬롯을 넘지 않습니다.
    - 그래도 넘치면 가장 오래된(가장 많이 사라진) 흔적부터 빠집니다.
  - 한 프레임에 반경의 5배 넘게 움직이면 순간이동으로 보고 그 구간에는 흔적을 남기지 않습니다.
- **처음 구현의 떨림 원인(같은 날 고침)**
  - 충격파용 잎 떨림 증폭이 밀어내기에도 걸려 눌린 풀이 최대 4배로 떨렸습니다.
  - 반경 안쪽 30%를 최대 힘으로 밀어서, 캐릭터 바로 밑 풀의 방향이 순간적으로 뒤집혔습니다.
  - 기울기가 금방 포화해서 반경 경계에서 켜짐/꺼짐처럼 동작했습니다.
  - 0.7 m마다 흔적 점이 최대 세기로 갑자기 생겨 합이 튀었습니다.
  - 반경이 작거나 상호작용체가 둘이면 흔적이 슬롯(16개)을 넘었습니다. 아직 힘이 남은 흔적이 잘려 풀이 일찍 튀어 올랐습니다.
- **종류별 반응**: `BotD/Lit`의 Character Push(`_InteractionResponse`, 기본 0)로 정합니다. 기존 Shock Amplitude 분류를 따라 머티리얼 21개에 넣었습니다.
  - 풀 1.5
  - 고사리·야생화 1.2
  - 관목 0.6
  - 나무·빌보드 0(반응 없음)
- **검증**: Hillside House Mudflat 언덕(45, 105)에 상호작용체를 두고 `map_capture`로 비교했습니다.
  - 터레인 나무로 구운 풀도 반응합니다.
  - 차량 설정에서 반경 안 풀이 바깥으로 눕습니다.
  - 이 맵의 풀은 0.7~1 m 간격이라 반경을 1 m보다 작게 하면 한두 포기만 움직입니다.

## 2026-12-02: 설계 변경 뒤 정리

- **네비게이션 옛 방식 제거**
  - 버전 2 이전 그리드를 읽는 코드를 지웠습니다(`SetData`, 단일 에이전트용 `blocks/edges`).
  - 프로필 없이 부르는 질의 함수를 지웠습니다. 이제 모든 질의는 프로필을 받고, `null`이면 첫 프로필을 씁니다.
  - 예전 그리드는 질의할 때 "다시 굽기" 예외를 던집니다. 플레이 테스터는 Play 전에 자동으로 다시 굽습니다.
- **`MapNavigation` 필드 정리**
  - `agentRadius/maximumSlope/maximumStep`을 지웠습니다. 이 필드가 굽기 때마다 Character 프로필을 덮어쓰던 버그도 함께 사라졌습니다.
  - 프로필 찾기는 `GetProfile`(모르는 이름은 예외)과 `FindProfile`(null 반환)로 통일했습니다.
- **규칙 일원화**
  - 맵별 `kindRules`와 `map_set_navigation_kind`를 지웠습니다. 프리팹의 `MapNavFootprint` 하나로 종류·통과·은신·모양을 정합니다.
  - 프리팹 배치(`MapPrefabPlacement`)도 원본 프리팹에 이 컴포넌트가 있으면 그 모양을 씁니다.
- **명령 정리**
  - `map_navigation_image`를 지웠습니다. `map_capture mode=navigation`으로 대체합니다.
  - `map_set_fog`를 지웠습니다. `map_set_atmosphere fog_density`로 대체합니다. 명령은 54개에서 51개가 됐습니다.
  - `map_configure_navigation`은 준 인자만 바꿉니다. 인자 이름은 `radius`, `max_slope`, `max_step`입니다. 이전에는 생략한 반경·경사·단차·셀 크기를 기본값으로 덮어썼습니다.
  - `map_bake_terrain_trees`도 준 옵션만 바꿉니다.
  - `map_unbake_terrain_trees`는 더 이상 빈 Foliage Trees 루트를 만들지 않습니다.
  - `map_find_route`와 `map_check_connections`는 굽고 나서 프로필이 바뀌어 기록되지 않은 물체가 있으면 `warning`을 돌려줍니다.
- **네비게이션 표시 통합**
  - Scene 오버레이, `map_capture` navigation, 플레이 테스터 G 오버레이가 `MapNavDebug`의 색·범례·메시를 같이 씁니다. 이전에는 색표 세 벌이 값과 우선순위가 서로 달랐습니다.
  - 입구→광장·건물 입구 경로 확인은 `MapNavigationAuthoring.CheckConnections` 하나로 모았습니다. Workspace 패널은 버튼마다 다시 굽지 않습니다.
- **식생 정리**
  - 레이어 인스턴스 열거는 `MapFoliageLayer.AllInstances()`로, 프리팹 루트 스케일 규칙은 `MapFoliagePrefabs`로 모았습니다.
  - 지역 값 검사는 `MapFoliageRegion.Problem()`으로 모았습니다.
  - 테마 적용 시 Tree 종류는 PrefabObjects 지역이 됩니다.
  - 터레인으로 구운 레이어를 고치면 경고가 나옵니다(보이지 않기 때문입니다). 인스펙터 분석, `needsTerrainTreeBake`, Workspace 메시지에서 알려 줍니다.
  - PrefabObjects 지역의 프리팹이 터레인 나무가 될 수 없으면 생성할 때 경고합니다.
- **Workspace 창**
  - "Grass Builder" 패널을 "Foliage"로 바꿨습니다.
  - 지역 Output 선택, Bake to terrain / Unbake / Tree root 버튼을 넣었습니다.
  - Plant는 PrefabObjects 지역이면 프리팹 오브젝트를 심습니다.
  - 네비게이션 범례 문구를 고쳤고, "mask"를 "manual block"으로 통일했습니다.
- **데모·임시 파일 제거**
  - `TireTrackDemo`, `TerrainSurfaceSample`과 메뉴 "Open Terrain Surface Test"·"Restore Test Road Layers", `Assets/Maps/TerrainSurfaceTest`를 지웠습니다.
  - 새 맵의 기본 Terrain Layer 4개와 `Terrain.mat`은 `Assets/Map Resources/Default Surfaces`로 옮겼습니다. GUID가 그대로라 기존 맵은 영향이 없습니다.
  - `MapGroundSurface`의 데모 전용 바퀴 무늬(`tread`)와 `StampSegment`의 무늬 인자를 지웠습니다.
  - `Assets/_Recovery`, `Assets/MapTestHost-…unity`, Assets 루트의 `New Terrain.asset`과 `NewLayer*.terrainlayer`를 지웠습니다. 테스트 설정은 중단된 실행이 남긴 호스트 씬을 다음 실행 때 지웁니다.
  - `MapResourceManagerWindow`의 깨진 글자(`쨌`, `??`)를 고쳤습니다.
- **테스트**
  - 평면 맵 생성·정리, 프리팹 저장, 터레인 나무, 물 띠, 잔디 묶음, 명령 결과 읽기를 `MapTestMaps`로 모았습니다. 이전에는 테스트 클래스마다 같은 코드가 8벌 있었습니다.
  - 옛 그리드 테스트를 지웠습니다.
  - 새 테스트: 배치 + Footprint, 프리팹 루트 스케일 2, `map_configure_navigation`의 부분 변경, 굽기가 프로필을 덮어쓰지 않는지. MapTool 테스트 45개가 통과합니다.
- **문서**: README와 스펙을 현재 설계 기준으로 다시 썼고, 날짜별 이력과 측정 기록은 이 문서로 옮겼습니다.
- **다시 굽기**
  - Pine Forest Test(버전 0 그리드)
    - 오브젝트 1,333개, 기록 제외 4개, 열린 칸 Character 85.2%·Vehicle 42.1%.
    - 광장 지점 (64, 64)이 소나무 줄기 위라 두 프로필 모두 DestinationBlocked입니다. 옛 그리드는 터레인 나무를 몰랐습니다. 0.8 m 옆 열린 칸까지는 경로가 있습니다.
  - Mountain Stream Valley
    - 기록 규칙 이전에 구운 상태였습니다. `Stream Water`에 `MapNavArea`를 붙였습니다.
    - 오브젝트 530개, 기록 제외 22개, 열린 칸 Character 91.3%·Vehicle 54.1%, 광장 Character 도달, Vehicle 불가.

## 2026-12-02: 프리팹 네비게이션 외곽과 칸 여유

- **Navigation Footprint 컴포넌트**(`MapNavFootprint`): 프리팹 루트에 붙여 이동 불가 범위를 직접 정합니다.
  - 원·회전 상자를 최대 8개까지 두고, 부품마다 높이를 줍니다.
  - Passable(막지 않음)과 GroundCover(은신만)로도 지정할 수 있습니다.
  - 인스펙터의 Fit from mesh와 Scene 핸들로 편집합니다.
- **자동 맞춤**: 컴포넌트가 없으면 콜라이더(없으면 가장 거친 LOD 메시)에서 단차보다 높은 부분만 잘라 회전 상자나 원으로 감쌉니다. 이전에는 전체 AABB를 썼습니다.
- **기록 규칙**
  - 어느 프로필도 막지 않는 물체는 기록하지 않습니다.
  - 높이는 실제 지면 기준으로 잽니다.
- **칸 여유**: 막힘 거리 = 반경 + `clearanceMargin`(기본 0.1 m)입니다. 이전에는 반경 + 0.354 m였습니다.
- **버그 수정**: 터레인 나무 heightScale 반영, 반전 스케일 루트의 외곽 방향.
- **측정**(Mountain Stream Valley 복사본)
  - 막는 칸: Character 11,656 → 9,616, Vehicle 30,134 → 27,434.
  - 바위 외곽 평균(옛 AABB → 맞춤): granite_M 19.3 → 14.2 m², rcCwC 73.4 → 65.4 m², RockSlussen 9.0 → 8.8 m².
  - 이 맵의 바위는 루트 스케일(11.9~20.7)로 실제로 크고 높아서 맞춤 효과가 작았습니다.
  - 렌더로 확인한 사실: 터레인 나무는 프리팹 루트 스케일을 적용하고 루트 회전은 무시합니다.

## 2026-12-02: 네비게이션 디버그 오버레이

- Scene 뷰에 그리드를 겹쳐 그립니다.
  - 켜기: **Map Tool → Navigation Grid Overlay**, 또는 Workspace 토글.
  - 프로필·모드(Blocking/Surface/Cost/Cover/Slope)·반경·불투명도·점유자 외곽선·마우스 칸 정보를 Scene 뷰 패널에서 고릅니다.
- 측정(256x256): 반경 40 m(약 2만 6천 칸) 메시 20~35 ms, 맵 전체(6만 5천 칸) 55~85 ms.
- Scene 뷰 그리기 경로에서 콘솔 오류 0개를 확인했습니다. 화면 캡처는 이 환경에서 에디터가 종료된 이력이 있어 쓰지 않았습니다.

## 2026-12-01: 네비게이션 점유 레이어와 프로필

- **그리드 구조**: 지형 층, 점유 층, 프로필 뷰의 세 층으로 나눴습니다.
  - 지형 층: 높이·경사·표면·은신·구멍
  - 점유 층: 점유자 표와 셀 색인
  - 프로필 뷰: 런타임에 캐시
- **이동 규칙**: 프로필 Character(반경 0.3 m)와 Vehicle(반경 1.6 m)이 막는 종류, 표면 비용, 경사·단차 한계를 각자 정합니다.
- **A\***: 8방향, 비용 가중.
- **물**: `MapNavArea`로 표면을 지정합니다.
- **추가 명령**: `map_navigation_query`, `map_set_navigation_surface`, 경로 명령의 `profile` 인자.
- **측정**(Mountain Stream Valley 복사본)
  - 점유자 552개(Tree 216, Bush 203, Rock 57, Prop 76), 은신 식물 9,086개.
  - 베이크 1.5초, 뷰 생성 Character 18 ms·Vehicle 53 ms, 경로 질의 평균 3.8 ms(최대 18.5 ms).
  - 무작위 40쌍 중 Character 28쌍, Vehicle 13쌍이 연결됐습니다.

## 2026-12-01: 나무 프리팹 루트와 터레인 베이크

- **식생 규칙 Output**: `MapFoliageRegion.output`(Instanced | PrefabObjects)과 `objectClearance`를 추가했습니다.
  - PrefabObjects로 만든 오브젝트는 맵 아래 `Foliage Trees` 루트에 생겨 하나씩 고칠 수 있습니다.
  - 옮겼거나 Pinned인 오브젝트는 다시 생성해도 남습니다.
- **터레인 베이크**
  - `Foliage Trees` 인스펙터에서 레이어와 선택한 나무 오브젝트를 터레인 나무로 굽고, 되돌리고(Unbake), 가져옵니다(Import).
  - 구운 나무에는 `lightmapColor.a = 253` 태그를 붙입니다.
- **측정**: 같은 맵에서 터레인 나무가 레이어 렌더러보다 프레임 시간이 약 2배 짧았습니다(1280x720, CPU+GPU).
  - 근접 33.9 → 15.7 ms
  - 소나무 24.8 → 9.4 ms
  - 중거리 31.1 → 16.1 ms
  - 원경 20.8 → 13.9 ms
- **검증**: 소나무 오브젝트 27개, 잔디 969개로 미리보기 → 잔디 베이크(969) → 잔디+나무(996) → Unbake(0, 오브젝트 27/27 활성)를 확인했습니다.
- **주의**: `unity command editor_window`로 Inspector를 캡처하면 D3D12 오류로 에디터가 종료됐습니다. 쓰지 마세요.

## 2026-12-01: 메뉴와 리소스 매니저

- 메뉴를 최상위 **Map Tool** 아래로 옮겼습니다.
- Map Resource Manager 필터는 다시 누르면 해제되고, 켜진 필터는 모두 강조됩니다.

## 2026-12-01: 식생 충격파

- **충격파**
  - 플레이 테스터에서 마우스 가운데 버튼이나 F 키를 누르면 충격파가 퍼집니다.
  - 코드에서는 `FoliageShockwave.Trigger(위치, 세기, 반경, 속도)`로 부릅니다. 동시에 4개까지 쓸 수 있습니다.
- **종류별 반응**: `BotD/Lit`의 Shock Amplitude / Damping / Frequency Scale로 조절합니다.
  - 나무 1/1/1
  - 관목 1.25/1.6/1.4
  - 고사리·야생화 1.5/2.0/1.7
  - 풀 1.8/2.6/2.2

## 2026-12-01: BotD/Lit 셰이더

- BotD 셰이더 그래프 3종을 직접 작성한 `BotD/Lit`로 바꾸고, 머티리얼 124개를 옮겼습니다.
- HDRP 시절의 양면 렌더링(잎 44개)과 투과(48개)를 되살렸습니다.
- `.hlsl`을 고친 뒤에는 그 파일과 `.shader`를 강제로 재임포트해야 반영됩니다.

## 2026-11-30: 기존 식생 시스템 제거

- 제거한 것
  - FoliageEngine(Grass Builder, Foliage Day, `FoliageManager`, GPU 컬링 컴퓨트 셰이더, V1 식생 파일)
  - 이를 쓰던 씬 `Black Mire`, `Hollow Acres`, `Rainy Dusk Homestead`, `AssetLibrary`
- 사본은 프로젝트 밖 `_Backup_FoliageEngine_Removal` 폴더에 있습니다.
- 테마와 분위기 프리셋(`wet_overcast`, `rainy_dusk`)은 남아 있습니다.

## 2026-11-28: 스플라인 길, 플레이 테스터, 해질녘 예제

- **스플라인 길**: `MapRoad`와 `map_add_road`·`map_edit_road`·`map_remove_road`·`map_rebuild_roads`를 추가했습니다.
  - 당시 예제 Black Mire에는 Main Road(crowned)와 Dirt Track(rutted)가 있었습니다.
- **플레이 테스터**: `MapPlayTester`(캐릭터·차량, 그리드 이동, 클릭 A*, 바퀴자국)와 `map_add_play_tester`를 추가했습니다.
- **해질녘 예제**: 예제 맵 Rainy Dusk Homestead(이후 삭제)를 위해 `rainy_dusk` 분위기와 `map_add_foliage_region`의 `scale_min/scale_max`를 추가했습니다.
  - 그 맵은 입구에서 목적지 3/3이 연결됐고, 식생 8,579개였습니다.

## 2026-11-27: 지면 표현

- 지형 셰이더에 POM, hex-tiling, 매크로 변화, 레이어 경계 노이즈를 넣었습니다. `map_set_ground`, `map_naturalize_surfaces`, `map_import_ground_layer`도 추가했습니다.
- **측정**
  - anti-tiling 끔/켬의 주기 상관계수: 0.91 → 0.13.
  - POM과 hex-tiling 비용: RTX 5070 Ti 4K에서 측정 잡음(±0.3 ms) 안이었습니다.

## 2026-11-25: 맵 리소스 매니저

- **Map Resource Manager**와 카탈로그 명령 9개를 추가했습니다.
- **검증**
  - 리소스 15개 등록, 테마 검색, 재스캔 후보 0개.
  - 새 맵 표면 4개와 식생 규칙 1개를 저장했다가 다시 열어 확인했습니다.
