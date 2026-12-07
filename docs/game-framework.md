# 게임 프레임워크

플레이 기능(플레이어, 몬스터, 총알, 포탑, 아이템, 인벤토리, 효과)은 `PWTA.Game` 어셈블리에 있다. Map Tool(`PWTA.MapTool.Runtime`)은 그 아래의 저작 라이브러리다. 게임은 맵의 지형, 네비게이션 그리드, 식생 충격파를 쓰지만 Map Tool은 게임을 모른다. 예외는 에디터의 `map_add_play_tester`로, 플레이어 스폰 포인트와 Game World를 씬에 놓는다.

변경 이력은 [changelog.md](changelog.md), 맵 쪽 동작(그리드, 플레이 테스터 이동과 키)은 [map-tool-spec.md](map-tool-spec.md)에 있다.

## 어셈블리와 폴더

`Assets/Scripts/Game/`

| 어셈블리 | 폴더 | 참조 | 담긴 것 |
| --- | --- | --- | --- |
| `PWTA.Game` | `Runtime/` | MapTool.Runtime, InputSystem, TextMeshPro, UnityEngine.UI, URP | 아래 전부 |
| `PWTA.Game.Editor` | `Editor/` | Game, MapTool.Runtime | `MainCharacterSetup`, `CoverWallSetup`, `MonsterSpawnPointEditor`, `ItemIconBaker` |
| `PWTA.Game.Tests` | `Tests/` | Game, Game.Editor, MapTool(+Editor, Editor.Tests) | Edit Mode 테스트 |

- 의존 방향은 한쪽뿐이다: MapTool.Editor → Game → MapTool.Runtime.
- 런타임 폴더
  - `Core/`: `GameWorld`, `GameManager`, `WorldGround`, `GroundProbe`(지점의 경사·표면·길), `Layers`(그리기용 레이어 이름과 일괄 지정), `GameEntity`, 팀·데미지(`Combat.cs`)
  - `Managers/`: 관리자 11개
  - `Entities/`: `Monster`, `MonsterWreck`(죽은 몬스터의 잔해·전리품), `MonsterBehavior`·`RobotSphereEnemy`, `Turret`
  - `Cover/`: `ICover`, `CoverWall`(낮은 벽), `CoverBox`·`CoverSpot`(벽 외곽과 가장 가까운 면)
  - `Projectiles/`: `Bullet`(날아가는 한 발), `BulletModel`(총알 프리팹의 루트: 탄 스펙 참조, 몸체, 트레일, 불꽃 색)
  - `Items/`: `Item`(땅에 떨어진 아이템 하나)
  - `Inventory/`: `Inventory`(칸 묶음), `ItemStack`, `IItemReceiver`·`ILootable`(`InventoryContracts.cs`), `LootRoll`(무작위 전리품)
  - `UI/Inventory/`: `InventoryScreen`(인벤토리 창 전체), `InventoryPanelView`, `ItemSlotView`·`ISlotListener`, `InventoryInteraction`(조작 규칙), `DragGhost`, `ItemTooltipView`, `UiKit`(코드로 UI 부품 만들기), `ItemIconPainter`(아이콘 없는 아이템의 대체 아이콘), `InventoryStyle`
  - `Effects/`: `IEffect`, `Debris`(처치 조각), `Flash`(불꽃), `MuzzleDistortion`(총구 폭발 굴절 하나)·`MuzzleShocks`(효과와 쿼드 풀)·`MuzzleDistortion.shader`, `ParticleBurst`·`ParticleBursts`(파티클 프리팹 한 번 재생과 인스턴스 풀)
  - `Impacts/`: 피격 효과(아래 "피격 효과"). `SurfaceDefinition`(재질), `ImpactEffect`(효과의 추상 클래스)·`Impact`(한 번의 맞음)·`IImpactView`(그리는 창구), `ParticleImpact`·`FlashImpact`·`ImpactEffectList`(효과 종류), `ImpactSet`(탄 종류의 재질별 효과표), `SurfaceCatalog`(지형 레이어·물리 재질 → 재질), `SurfaceMarker`(배치물의 재질), `SurfaceRules.cs`(`ISurfaceProbe`, `ISurfaceRule`과 규칙 4개, `WorldSurfaces`), `ImpactView`(월드의 `IImpactView`)
  - `Player/`: `Player`, `PlayerInput`, `IPlayerCommandHandler`, `GridMotor`, `RouteFollower`, `PlayerMovement`, `IGroundTraveler`·`IStride`·`ScriptedStride`(`Strides.cs`), `RootMotionStride`·`RootMotionAim`, `PlayerAim`, `PlayerCover`·`CoverSettings`, `StatusLine`, `PlayerBody`, `PlayerWeapon`, `GameCamera`, `CameraFraming`, `CameraShake`·`CameraShakeTuning`·`ICameraShake`(`CameraShake.cs`), `RecoilShakeListener`(근처 사격으로 카메라 흔들기), `GameHud`, `GunSights`, `AimSway`·`AimSwaySettings`, `Crosshair`, `PlayerDebugTools`, `PlayerInventory`(배낭), `PlayerLooting`(잔해 열기), `ApproachOrder`(걸어가서 행동), `IClickClaimer`·`IHudArea`(`IPlayerCommandHandler.cs`)
  - `Spawning/`: `PlayerSpawnPoint`(Play 시작 때 플레이어가 들어오는 곳), `MonsterSpawnPoint`(맵에 놓는 스폰 포인트), `IMonsterSpawner`, `SpawnSchedule`(빈도 규칙), `SpawnArea`(회전된 사각 영역), `SpawnKind`(종류와 가중치)
  - `Weapons/`: `HeldGun`(무기 프리팹의 루트: 총 스펙·총알 프리팹 참조, 총구·섬광, 왼손 그립)
  - `Data/`: `GunDefinition`, `ProjectileDefinition`, `ItemDefinition`, `MonsterDefinition`, `Gun`, `IGunHolder`, `MuzzleDistortionSettings`, `RecoilShakeSettings`
- `Runtime/AssemblyInfo.cs`가 `PWTA.Game.Editor`와 `PWTA.Game.Tests`에 internal을 연다. 정의 에셋과 월드 설정의 `internal set`은 이 두 곳(에셋 만들기, 테스트)만 쓴다.
- 테스트 어셈블리는 `MapTestMaps`·`TestMap`(MapTool 테스트의 internal)을 `InternalsVisibleTo`로 쓴다. 씬 준비는 `GameTestSceneSetup`이 한다(`MapTestSceneSetup`을 물려받음. SetUpFixture는 자기 어셈블리에만 걸린다).

## GameWorld

씬마다 하나 있는 MonoBehaviour다. 정적 싱글턴은 없다. 찾을 때는 `GameWorld.Find()`, 관리자는 월드를 거쳐 쓴다(`world.Monsters`, `world.Get<ItemManager>()`).

- **관리자 순서**: 만들기·초기화·틱은 이 순서, 종료는 거꾸로다.
  1. `Characters`(`CharacterManager`)
  2. `Projectiles`(`ProjectileManager`)
  3. `Monsters`(`MonsterManager`)
  4. `Turrets`(`TurretManager`)
  5. `Items`(`ItemManager`)
  6. `Loot`(`LootManager`)
  7. `Effects`(`EffectManager`)
  8. `Covers`(`CoverManager`)
  9. `Spawns`(`SpawnManager`)
  10. `Graphics`(`GraphicsOptionsManager`)
  11. `Farm`(`FarmManager`)
  - 총알이 몬스터보다 먼저 움직인다(이전 전투 오브젝트와 같은 순서). 포탑은 몬스터가 움직인 뒤 겨눈다. 스폰 포인트는 맨 끝에서 플레이어 위치가 갱신된 뒤 돈다.
- **틱**: Play에서는 `Update`가 `Tick(min(deltaTime, 0.1))`을 부른다. `Now`는 틱의 합이다. 월드는 몬스터를 스스로 내지 않는다. 몬스터는 스폰 포인트(`MonsterSpawnPoint`)에서만 나온다.
- **실행 순서**: `[DefaultExecutionOrder(-100)]`이라 Awake에서 관리자를 먼저 만든다. 플레이어는 이때 `CharacterManager`가 스폰 포인트에서 만들어 넣는다. 포탑은 Start에서 들어온다.
- **땅**(`Ground`, `WorldGround`): 맵의 그리드(Character 프로필)에서 높이와 이동 가능 여부를 얻는다. 그리드가 없으면 지형, 둘 다 없으면 평평한 땅이다. 처음 쓸 때 씬에서 찾는다.
- **이벤트 연결**: 몬스터가 죽으면 `MonsterManager.Died`가 몸을 잔해 모양으로 바꾸고(`Monster.ShowWreck`) `Monsters.Killed`를 낸다. 월드는 `Effects.Burst`(조각 4개와 작은 불꽃), `Effects.GrassShock`(그 자리에서 잔디 충격파)과 `Loot.Wreck`(잔해에 전리품을 채움)을 부른다. 땅에 아이템을 뿌리지 않는다. `MonsterManager.Died`는 `GameWorld.ReportKill`도 부른다. 이것이 월드의 `Killed`(모든 대상) 이벤트를 내고, 쏜 쪽이 `IKillCredit`이면 처치를 알린다(포탑의 처치 수).
- **종료**: `Shutdown()`(파괴될 때도 불림)이 관리자를 거꾸로 닫는다. 각 관리자는 만든 오브젝트 루트와 머티리얼을 지운다. 닫힌 월드는 틱하지 않고, 총도 쏘지 않는다.
- **설정**(인스펙터, `Assets/Map Resources/Game World.prefab`). 직렬화 필드는 `private`이고, 코드는 읽기 프로퍼티(`world.MonsterSettings.Kinds` 등)로 읽는다.
  - `monsterSettings`: `kinds`(종류를 정하지 않은 스폰 포인트가 고르는 MonsterDefinition 목록, 비면 기본 Test Shape), `homePlacement`(로봇이 향하는 집 배치 이름)
  - `itemSettings`: `pickupDelay` 0.5초, `magnetAcceleration` 30, `magnetMaxSpeed` 18
  - `lootSettings`: `pool`(잔해 전리품을 고르는 아이템 목록, 가중치는 각 아이템의 `dropWeight`. 비면 그 몬스터 종류의 `drops`), `slots` 8(전리품 칸 수), `stacks` 2~6(스택 수), `maxPerStack` 5(한 스택 최대 개수), `wreckLifetime` 180초(아무도 비우지 않은 잔해가 남는 시간, 0이면 비울 때까지), `maxWrecks` 20(동시에 서 있는 잔해 수. 넘으면 가장 오래된 것이 사라진다), `reach` 2.2 m(걷지 않고 열 수 있는 거리)
  - `effectSettings`: `minWaveInterval` 0.25초, `grassShock`(처치와 디버그 F 키가 보내는 절차적 잔디 충격파: 세기 1, 8 m/s, 폭 1.5 m, 반경 12 m), `impactGrassShock`(총알이 떨어진 곳의 작은 잔디 충격파: 세기 0.5, 10 m/s, 폭 0.8 m, 반경 4 m. 세기 0이면 끔), `muzzleDistortion`(총구 충격파 머티리얼 `Assets/Map Resources/Effects/Muzzle Distortion.mat`. 비면 그리지 않음), `surfaces`(땅과 배치물의 재질 카탈로그 `Assets/Map Resources/Impacts/Surface Catalog.asset`. 비면 `SurfaceMarker`만 알려 준다)
  - `graphicsOptions`: `grass`(시작 잔디 품질 `GrassQuality`. 밀도 비율, 거리, 잔디 그림자. 기본 High = 1, 80 m, 그림자 켬)
- **테스트용**: `GameWorld.Create(ground, name)`는 초기화된 월드를 바로 만든다(땅을 안 주면 평지). 테스트는 `world.Tick(dt)`을 직접 부르고, 몬스터는 `Monsters.SpawnAt`(테스트 도우미 `TestMonsters.Spawn`)으로 만든다.
- **월드가 없는 씬**: 플레이어가 경고를 남기고 기본 월드를 만든다. 몬스터 종류와 드롭은 기본값이다.

## 관리자

모두 `GameManager`(일반 C# 클래스)를 물려받는다: `World`, `Initialize()`, `Tick(dt)`, `Shutdown()`. 자기 오브젝트는 월드 아래 자식 루트(`Monsters`, `Projectiles`, `Items`, `Effects`)에 둔다.

관리자는 만들기, 풀, 수명, 세기, 조회, 이벤트만 맡는다. 움직임과 상태 전이는 객체가 스스로 한다: `Bullet.Fly`, `Item.Tick`, `IEffect.Tick`. 관리자는 그 결과(멈춤, 획득, 만료, 끝남)를 보고 풀로 돌리거나 센다.

| 관리자 | 맡는 것 |
| --- | --- |
| `CharacterManager` | Play 시작 때 씬의 `PlayerSpawnPoint`에서 로컬 플레이어를 만든다(`SpawnLocalPlayer`. 씬에 이미 놓인 플레이어가 있으면 만들지 않음). 플레이어 목록, `LocalPlayer`(처음 들어온 플레이어), `Anchor`(몬스터가 둘러싸고 나는 곳. 테스트는 아무 transform이나 줄 수 있음), 아이템 수집기(`ItemCollector`) |
| `ProjectileManager` | `Fire`(총알 프리팹의 복사본을 풀에서 꺼내 발사, 프리팹이 없으면 `DefaultBullet`, 총구 충격파), 매 틱 각 `Bullet`을 날리고 멈춘 것은 트레일이 사라질 때까지 두었다 프리팹별 풀로, 맞힘(`Damaged`: 불꽃·데미지·`Hit` 이벤트)과 빗나감(`Missed`: 불꽃·몬스터 놀람·착탄 충격파) 처리, `Shots`·`Hits`·`BulletCopies`·`LastFireWaveOrigin` |
| `MonsterManager` | 생성(`SpawnAt(kind, 위치, spawner, health)`), 몬스터 틱, 죽음(스스로 되살리지 않음. 스폰 포인트가 `Respawn`으로 되살림), `Startle`, `Nearest`, `All`·`AliveCount`·`Kills`, `Killed` 이벤트 |
| `TurretManager` | 씬 포탑 등록과 틱 |
| `ItemManager` | 드롭(`Drop`. 수확 등. `DropFrom`은 남아 있지만 처치는 쓰지 않는다), 매 틱 각 `Item`을 움직이고 획득·만료를 받아 세기와 풀, 수집기가 받지 못한 아이템은 바닥에 다시 둠, 종류별 머티리얼, `Collected`·`PickedUp`·`TotalValue`, `ItemCollected` 이벤트 |
| `LootManager` | 잔해: 몬스터가 죽으면 `Wreck(monster)`가 잔해를 세우고 `LootRoll`로 전리품을 채운다. 매 틱 각 잔해의 `Tick`(비었거나 수명이 지나면 끝), 끝난 잔해를 치움(먼지 불꽃, 몬스터 끄기, `WreckCleared` 이벤트), `maxWrecks` 초과 시 가장 오래된 것부터 치움, `Nearest(점, 반경)`, `Clear(잔해)`, `Wrecks`·`Cleared` |
| `SpawnManager` | 씬의 `MonsterSpawnPoint` 목록. Play에서 시작할 때 씬의 포인트를 넣고, 뒤에 시작한 포인트는 스스로 들어온다(`Join`). 매 틱 각 포인트의 `Tick`을 부른다. 몬스터를 내는 유일한 곳이다. |
| `GraphicsOptionsManager` | 실행 중에 바꾸는 그래픽 옵션(옵션 메뉴가 부를 곳). 지금은 지형 잔디: `SetGrass(GrassQuality)`가 월드 씬의 지형에 바로 적용한다(`GrassQualityControl`). Play에서는 `graphicsOptions.grass`로 시작한다. 씬이 아직 로드 중이면(월드 Awake 시점) 기다렸다가 첫 틱에 적용한다. 종료할 때 지형과 공유 잔디 머티리얼을 원래 값으로 되돌린다. 에디터 모드 월드는 지형을 건드리지 않는다. `Grass`, `GrassPending`, `GrassTerrains` |
| `CoverManager` | 엄폐물(`ICover`) 목록. 벽이 스스로 들어오고 나간다(`CoverWall.Join`, 파괴). `TryFindNearest(발, 거리)`가 가장 가까운 벽면(`CoverSpot`)을 준다. 틱은 없다. |
| `EffectManager` | 공용 머티리얼(`LitTemplate`, `Emissive`, `Additive`, `Keep`), 불꽃(`Flash`)과 처치 조각(`Debris`) 만들기와 틱(`IEffect`), 식생 충격파(`FireWave`, 간격 제한 `ImpactWave`. 월드 씬의 `FoliageEffects.Shockwaves`로 보낸다), `FoliageWaves`, 절차적 잔디 충격파 `GrassShock(위치, 설정?, 출처?)`(설정 생략 시 `EffectSettings.GrassShock`. `FoliageEffects.GrassWaves`로 보낸다, Play에서만. 동시에 8개가 함께 퍼진다): 처치, `ImpactWave`(함께 `impactGrassShock`), 총 발사(`ProjectileManager.Fire`가 총의 `fireGrassShock`을 쏜 쪽을 출처로 보낸다. 유지 시간 안의 다음 발사는 같은 파동을 이어 간다), `GrassShocks`, 총구 충격파 `MuzzleShock(총구, 방향, 설정)`(`ProjectileManager.Fire`가 총의 `fireDistortion`으로 부른다. Play에서만 그리고 셈은 언제나 한다. 쿼드는 풀에서 다시 쓴다. `Distortions`·`DistortionCount`·`DistortionViews`), 피격 이펙트 `HitBurst(프리팹, 위치, 방향, 크기)`(파티클 프리팹을 한 번 재생. `ParticleImpact`가 부른다. Play에서만 재생하고 셈은 언제나 한다. 프리팹별 풀, 동시 최대 24개이고 넘으면 가장 오래된 것을 다시 쓴다. `HitBursts`·`HitBurstCount`·`HitBurstViews`), 피격 효과가 그리는 창구 `Impacts`(`ImpactView`: 파티클은 `HitBurst`, 구 불꽃은 색마다 머티리얼 하나로 `Spark`. 테스트는 기록용으로 바꿔 끼운다) |

## 엔티티와 팀

- `GameEntity`(MonoBehaviour 기반): `World`(관리자가 넣음), `Team`, `Center`.
  - `Player`: 팀 Player, 가운데는 발밑 0.9 m 위(엄폐로 앉으면 0.55 m)
  - `Monster`: 팀 Monster, `ITarget`
  - `Turret`: 팀 Player(플레이어 편), `IGunHolder`, `IKillCredit`
- `Team`: `Neutral`, `Player`, `Monster`. 총알은 자기 팀을 다치게 하지 않고 지나간다(`Teams.Hostile`). `Neutral`(주인 없는 총알 포함)은 모두와 적대한다.
- 계약(`Core/Combat.cs`). 엔티티는 서로를 구체 클래스(`Monster`)가 아니라 이 계약으로 안다.
  - `IDamageable`: `Team`, `Alive`, `Center`, `TakeDamage(in DamageInfo)`. 총알은 콜라이더에서 `GetComponentInParent<IDamageable>()`로 찾는다.
  - `ITarget : IDamageable`: 겨누고 싸울 수 있는 몸체. `Body`(루트 transform), `Velocity`(앞질러 쏘기), `Health`, `MaxHealth`. 포탑과 플레이어 조준과 HUD가 쓴다.
  - `ITargetSource`: 대상을 가진 관리자(`MonsterManager`). `GameWorld.CollectTargets(team, list)`가 모든 소스에서 그 팀에 적대인, 살아 있고 활성인 대상을 모은다.
  - `IKillCredit`: 자기 총알의 처치를 알고 싶은 쪽(`Turret`). `GameWorld.ReportKill`이 사수 transform의 부모 쪽에서 찾아 `CreditKill`을 부른다.
  - `Targets`: `IsGone`(파괴된 Unity 객체도 null로 봄), `IsEnemy`, `EnemyAt(collider, team)`.
- 새 적 종류는 `ITarget`을 구현하고 그 관리자가 `ITargetSource`를 구현하면, 포탑과 조준이 고치지 않고 다룬다.
- `DamageInfo`(읽기 전용 값, 생성자로 만든다): `Amount`, `SourceTeam`, `Direction`(넉백 방향), `Point`, `SourcePosition`(맞은 쪽이 달아나는 기준), `Source`(사수 transform). 예: `new DamageInfo(100, Team.Player, source: turret.transform)`.
- 사수의 팀은 `IGunHolder.transform`의 부모 쪽 `GameEntity`에서 읽는다. 없으면 Neutral.

## 플레이어

`Player`는 캐릭터 하나다(차량은 2026-12-03에 뺐다). 부품을 묶고 프레임마다 무엇을 할지 정한다. 일은 부품이 한다.

| 부품(일반 클래스) | 맡는 것 |
| --- | --- |
| `GridMotor` | 프로필 하나로 그리드 위를 움직인다: `TryMove`(막히면 X나 Z로 미끄러짐), `Stand`(땅 높이, 세우기), `OpenSpotNear`. `ForMapOf`가 맵과 프로필(`Character`, 없으면 첫 프로필)을 찾고, `Preload`가 Awake에서 뷰를 미리 만든다. |
| `RouteFollower` | `PlanTo`(A*, 막힌 칸이면 4 m 안 같은 구역의 열린 칸, 없으면 거절과 빨간 고리), `DirectionFrom`(다음 지점 쪽 방향), `Advance(body, distance)`(경로선을 따라 그 거리만큼 걷기, 도착하면 "Arrived."), `ReplanIfBlocked`, `Remaining` |
| `PlayerMovement` | 이동량을 몸에 적용한다(`IGroundTraveler.Travel`). 경로 중이면 이동량의 길이만큼 경로선을 따라가고(방향은 무시해서 계획한 경로를 벗어나지 않음), 아니면 `GridMotor.TryMove`로 그리드가 허락하는 곳만 간다. 그 뒤 땅에 세운다. 바라보는 방향(`Heading`, `Turn`, `Settle`), 실제 지면 속도(`Speed`, `Measure`)도 맡는다. 총을 쏴도 몸은 밀리지 않는다. |
| `ScriptedStride` | `IStride`. 의도한 속도 × dt를 바로 `Travel`로 넘긴다. 캡슐, 루트 모션이 꺼진 모델, 테스트가 쓴다. |
| `PlayerAim` | 커서 광선이 가리키는 것: 적대 `ITarget`이면 그 가운데, 땅이면 0.5 m 위, 허공이면 광선 위 사거리 너머. `Target`, `Point`, `Yaw` |
| `PlayerCover` | 엄폐 상태(앉음, 일어남, 없음). 매 프레임 가까운 벽, 원하는 속도, 방아쇠를 받아(`Tick`) 상태를 바꾸고, `Steer`가 엄폐 중의 이동을 벽 따라 옆걸음으로 바꾼다. 아래 [엄폐](#엄폐) 참고. |
| `StatusLine` | 상태 메시지와 표시 시간. HUD가 보여 준다. |

`Player`에는 이동 속도, 총, 자석, 걷기(카메라 기준 WASD, 커서 쪽 보기, 뒷걸음 0.75배)가 남는다. 테스트용 진입점은 `Step`, `SetDestination`, `AimAt`, `Shoot`, `ResetToSpawn`이다.

- **이동 순서**(매 프레임 `Step`)
  1. `Player`가 의도한 속도(WASD 또는 경로 다음 지점 쪽, `walkSpeed`·`runSpeed` × 총 무게 × 뒷걸음)와 heading을 정한다.
     - 엄폐(`PlayerCover`)가 그 속도를 받아 상태를 정하고, 엄폐 중이면 벽 따라 옆걸음으로 바꾼다. 사격은 이 뒤에 한다.
  2. `PlayerBody.Animate`가 그 속도를 Animator 매개변수로 넣는다.
  3. `PlayerBody.Stride.Step`이 이동량을 만든다.
  4. `PlayerMovement.Settle`이 반동을 적용하고 몸을 세운다.
- **이동량 공급원**(`IStride`)은 `PlayerBody.Build`가 한 번 고른다. 모델 Animator의 Apply Root Motion이 켜져 있으면 `RootMotionStride`이고, 아니면 `ScriptedStride`다.
  - 앉아 있는 동안(`PlayerBody.Crouch(true)`)은 `ScriptedStride`를 쓴다. 앉은 포즈에는 루트 모션이 없기 때문이다.
  - `RootMotionStride`는 Animator와 같은 오브젝트에 붙는다. `OnAnimatorMove`에서 `animator.deltaPosition`을 `PlayerMovement.Travel`로 넘긴다(Update 뒤, 카메라 LateUpdate 전).
  - 이 컴포넌트가 `OnAnimatorMove`를 처리하므로 Animator가 모델을 직접 옮기지 않는다. 모델은 몸체 발밑(로컬 0)에 남는다.
  - 거리는 루트 모션에서, 방향은 의도한 속도에서 가져온다(`RootMotionAim`). 서 있을 때(의도 없음)는 클립의 남은 이동을 그대로 쓴다.
    - 이유: 라이플 클립에는 옆·뒤 걷기가 없다. 그래서 느린 옆걸음에는 앞으로 걷기가 섞이고, 클립 자체의 방향이 최대 18° 비껴간다.
  - 루트 모션이어도 그리드 제약, 경로, 반동은 그대로다. 실제 속도는 클립이 정한다. `walkSpeed`·`runSpeed`는 블렌드 트리에 넣는 요청 속도다.
    - 측정값: 걷기 요청 2.9 → 2.5 m/s, 뒷걸음 2.2 → 1.8, 옆 2.9 → 3.0~3.2, 달리기 5.9 → 5.4.
  - 벽에 막히면 이동은 거부되지만 다리는 걷는 모션을 계속 재생한다.

같은 오브젝트의 다른 부분은 각자 컴포넌트다. 없으면 Awake에서 붙인다(`RequireComponent`).

| 컴포넌트 | 맡는 것 | 설정 |
| --- | --- | --- |
| `PlayerBody` | 캐릭터 모델(또는 캡슐), Animator 구동, 이동량 공급원(`Stride`) 선택, 무기 모델을 손에 들기(`Hold`), 식생 밀기 | `characterPrefab`, `pushRadius`·`pushStrength`·`pushRecovery` |
| `GameHud` | 화면 왼쪽 위 디버그 패널. 처음에는 숨겨져 있고 `~`(백쿼트) 키로 보이고 숨긴다. 배낭 창이 열려 있으면 그 오른쪽에 그린다. 패널 위 클릭은 월드로 가지 않는다(`Covers`). | `showHud`(기본 꺼짐) |
| `Crosshair` | 커서 대신 그리는 조준 표시(화면 공간, `OnGUI`). 커서 자리에 가운데 점과 네 갈래 틱, 틱 간격 = 최소 5 px + 지금의 흔들림 폭. 흔들리지 않는다(흔들림은 조준선이 보여 준다). 총이 대상을 겨누면 빨강, 장전 중이면 흐림. 커서가 게임 위에 있으면 시스템 커서를 숨기고, HUD 위에서는 다시 보인다. | 틱 길이·두께·최소 간격·색 |
| `GunSights` | 총 상태 표시: 캐릭터 중심에서 커서 쪽 조준선(대상 위면 끝이 빨강, 25 m), 장전 중에는 조준선을 감추고 발밑에 원형 쿨타이머(반경 0.85 m, 흐린 바탕 고리 위로 노란 호가 화면 위쪽에서 시계 방향으로 참). 선은 플레이어의 자식이라 함께 지워진다. `Refresh(GunSightState)`로 플레이어 없이 테스트한다. | 조준선 길이·폭·색, 링 반경·폭·색 |
| `PlayerDebugTools` | 경로선과 목적지 고리, G 격자 오버레이, 커서 위치 충격파(식생, 그리고 월드가 있으면 절차적 잔디 `GrassShock`) | `showGrid`, 반경, 모드, 충격파 세기·반경·속도 |
| `GameCamera` | 3인칭 궤도 카메라(오른쪽 드래그, 휠). `GameCamera.Follow`가 메인 카메라에 붙이고, 월드 지형(`WorldGround`) 위 0.6 m 아래로는 내려가지 않는다. 테스트는 `Attach`와 `Step(CameraControls, dt)`로 움직인다. | `framing`, `groundClearance` |
| `CameraFraming` | 화면 구도 계산(상태 없음). ① 커서 쪽으로 시점 밀기: 화면 중심 15% 안은 그대로. 커서가 가장자리까지의 70%(`limitPull`)에 오면 캐릭터가 화면 가장자리에서 1/3 안쪽 경계(가운데 1/3)에 닿는다. 어느 방향이든 같고, 미는 거리는 카메라 거리의 60%(`maxSlide`)까지라 경계가 더 먼 경우(낮은 각도에서 아래쪽 커서)에는 캐릭터가 안쪽에 머문다. 캐릭터는 이 경계를 넘지 않는다. ② 커서가 그보다 더 나가면 나간 만큼 궤도 각도에서 10°로 서서히(초당 1.5) 낮춰 앞을 본다. 방향과 상관없다. 좌우로는 돌지 않는다(조준이 커서 화면 위치로 정해져, 돌면 조준이 따라 밀리기 때문). 낮추는 정도는 커서 위치로만 정해져 되먹임이 없다. ③ 줌인(10 m보다 가까움): 최대 14° 낮추되 6° 아래로는 안 내리고, 한계 안에서 앞을 본다. 오른쪽 드래그 중에는 밀린 시점을 유지한다. | 위 값 모두(`screenMargin`, `limitPull`, `maxSlide`, `forwardPitch`, `forwardSharpness` 포함) |

- **입력**: `PlayerInput.Read()`가 키보드·마우스를 `PlayerCommands`에 담는다. `Player.Step(commands, dt)`가 그것대로 한 프레임 움직인다. 테스트나 AI는 장치 없이 명령을 직접 넣는다.
- **명령 처리**: `Step`은 매 프레임 명령과 커서 광선을 같은 오브젝트의 모든 `IPlayerCommandHandler`에 넘긴다. HUD는 `~`, `PlayerBody`는 L, `PlayerDebugTools`는 G·Shift+G·F/가운데 클릭을 스스로 처리한다. 새 도구는 이 인터페이스를 구현한 컴포넌트를 붙이면 되고, `Player`는 고치지 않는다.
- **동적 로딩**: 플레이어는 씬에 놓지 않는다. 맵의 `PlayerSpawnPoint`(인스펙터 `player`: 플레이어 프리팹)가 위치와 방향을 정한다.
  - Play가 시작되면 Game World가 Awake에서 프리팹 복사본을 포인트 위치에 만든다. 방향은 포인트의 yaw만 따른다. 복사본은 포인트의 부모(맵 루트) 아래에 두고 `Characters.Add`로 넣는다.
  - 포인트가 여럿이면 첫 포인트를 쓰고 경고한다. 프리팹이 비면 경고하고 아무도 들어오지 않는다.
  - 씬에 이미 놓인 플레이어가 있으면(예전 맵) 포인트에서 만들지 않고 그 플레이어를 쓴다.
  - 플레이어의 시작 위치(Backspace 리셋)는 들어온 자리, 곧 스폰 포인트다.
- **월드 참가**: 자기를 만든 월드에 이미 들어 있다. 씬에 놓인 플레이어는 Start에서 씬의 월드에 들어간다(`Characters.Add`). 어느 쪽이든 Start에서 자석(`ItemCollector`)을 받는다. 반경은 `magnetRadius`(3.5 m).
- **조작**(이동·경로·키)은 [map-tool-spec.md의 플레이 테스터](map-tool-spec.md#플레이-테스터)에 있다.

### 캐릭터 모델과 애니메이션

- `PlayerBody.characterPrefab`(기본 `Assets/Characters/Prefab/Character.prefab`. 코드는 GUID로 찾으므로 옮기거나 이름을 바꿔도 된다)이 캐릭터 몸체다. 비우면 캡슐이다.
  - 몸체 발밑에 놓이고 몸체가 바라보는 방향을 본다. 콜라이더는 지운다(클릭과 총알이 지나가게).
  - 프리팹의 BotD `PlayerCharacter`는 남아 있지만, `PlayerController`가 없어 아무 일도 하지 않는다.
- 프리팹의 T-Pose 모델에 Animator(`Assets/Characters/MainCharacter.controller`)가 있다. `Planting Day/Set Up Main Character Animation` 메뉴(`MainCharacterSetup.Run`, Game.Editor)가 다시 만든다. 매개변수 이름은 `PlayerBody`의 상수다.
  - 아바타: **Humanoid**. T-Pose.fbx에서 만든 아바타를 쓴다(mixamorig 뼈가 자동으로 매핑된다). 클립은 이 아바타를 복사해 쓴다.
    - Generic을 쓰지 않는 이유(2026-12-04 시험)
      - 루트 노드가 없으면 엉덩이 이동이 포즈에 남는다. 모델이 한 주기 동안 2.2 m 앞서 갔다가 되돌아왔다.
      - 엉덩이를 루트 노드로 두면 이동이 클립마다 그 클립 엉덩이의 방향 기준이 된다. Walk Forward는 40° 왼쪽, Run Right는 거의 앞으로 갔고, 모델이 0.9 m 파묻혔다.
  - 루트 모션
    - 걷기·달리기와 Running Dive Roll은 몸 중심의 XZ 이동을 루트 모션으로 뺀다. 이 값이 몸체를 옮긴다(`applyRootMotion` 켬, 위 "이동량 공급원" 참고).
    - 제자리 클립(대기, 사격, 장전, 사망)은 XZ를 포즈에 굽는다(Bake Into Pose). 대기 4초간 이동 0.000 m.
    - 클립의 회전은 포즈에 굽고, 캐릭터의 몸 방향은 코드로 정한다.
    - 높이는 포즈에 굽고 기준은 Feet다(발이 땅에 닿음). 몸체 높이는 그리드가 정한다.
  - 재생은 Animator가 맡는다. 코드는 매개변수를 넣고 사격 중에는 Animator의 Humanoid IK에 양손 목표를 전달한다. 레이어는 두 개다.

    | 레이어 | 마스크·혼합 | 상태 | 매개변수 |
    | --- | --- | --- | --- |
    | Locomotion(기본) | 전신 | `Idle`(기본), `Move`(2D 블렌드 트리), `Roll`, `Death`, `Crouch` | `Moving`, `MoveX`, `MoveZ`, `MoveScale`, `Roll` 트리거, `Dead`, `Crouch` |
    | Actions | 상체(`MainCharacter Upper Body.mask`, Humanoid 부위: 몸통·머리·팔·손. 루트와 다리 제외), Override | `Hold`(기본), `Fire`, `Reload`, `CrouchHold` | `Fire`·`Reload` 트리거, `ReloadSpeed`, `Crouch` |

  - Locomotion
    - `Idle`: Rifle Idle 전체(8.6초). `Moving`이 켜지면 `Move`로 0.15초에 넘어가고, 꺼지면 0.2초에 돌아온다. `PlayerBody`는 의도한 속도가 0.05 m/s를 넘으면 `Moving`을 켠다.
    - Space로 구른다. 이동 키를 누른 상태에서는 입력 방향으로, 제자리에서는 몸이 바라보는 방향으로 구른다. 그리드의 이동 판정을 적용하고 구르는 동안 사격을 잠시 멈춘다. 동작이 끝나면 `Moving`에 따라 대기 또는 이동으로 돌아간다.
    - `Dead`를 켜면 `Fall Over`를 재생하고 마지막 자세를 유지한다.
    - `Crouch`를 켜면 `Idle`·`Move`에서 0.25초에 `Crouch`(엄폐 자세)로 간다. 끄면 `Moving`에 따라 `Idle`이나 `Move`로 0.2초에 돌아온다. `Crouch`에서도 구를 수 있다.
      - 모션은 Freeform Directional 2D 트리 `Crouch Move`(MoveX, MoveZ)다. 가운데 `Idle Crouching`(머리 1.0 m), `Walk Crouching Right` (1.97, 0), `Walk Crouching Forward Left` (−1.39, 1.39).
      - 좌표는 편집 모드에서 캐릭터에 클립을 재생해 잰 루트 모션 속도(m/s)다. 같은 방법으로 Walk Forward는 1.86(Play에서 1.84)이다.
      - 웅크려 걷기는 다른 이동처럼 루트 모션으로 움직인다.
    - `Move`: Freeform Directional 2D.
      - 가운데: Rifle Idle Anchor(Rifle Idle의 처음 20프레임, 0.67초).
      - 바깥: Walk Forward (0,1.84), Rifle Run (0,4.13), Run Backward (0,−4.61), Run Left/Right (∓4.61,0).
      - 좌표는 Play 모드에서 클립 하나씩 잰 루트 모션 속도(m/s)다. `AnimationClip.averageSpeed`는 걷기를 8%, 달리기를 34% 낮게 보고해서 쓰지 않는다.
    - Idle을 트리 가운데에 두지 않는 이유: 블렌드 트리는 섞인 클립의 주기를 맞춘다. 8.6초 Idle과 0.5초 달리기를 반반 섞으면 달리기와 그 루트 모션이 약 9배 느려졌다(뒷걸음 0.23 m/s). 짧은 Anchor는 주기가 달리기와 비슷하다.
    - 가운데 점이 있어야 클립보다 느리게 갈 수 있다(뒷걸음 = 뒤로 달리기 반). 순수한 옆걸음에 다른 방향 클립이 섞이는 것도 줄어든다.
    - 입력은 몸체가 **의도한** 지면 속도를 몸체 기준으로 바꾼 값이다(`MoveX`, `MoveZ`, 0.08초 감쇠). 실제 속도를 넣으면 루트 모션에서는 멈춘 몸이 영원히 출발하지 못한다(속도 0 → Idle → 이동 0). 4.4 m/s보다 빠르면 `MoveScale`만큼 재생이 빨라지고, 루트 모션도 그만큼 빨라진다.
  - Actions: 하체는 계속 Locomotion을 따르고, 상체만 이 레이어가 덮는다.
    - `Hold`: 동작 사이의 상체. Rifle Idle 전체를 재생해 걷기·달리기 중에도 총을 든 대기 자세를 유지한다.
      - 이 Humanoid에서는 모션 없는 빈 상태도 걷기 팔 흔들림을 보여 주지 않았다. 가중치 1인 Override 레이어는 빈 상태에서도 아래 레이어의 상체를 가린다.
      - 그래서 상체 전용 Steady 레이어를 Actions 아래에 두는 방식은 효과가 0이었다.
      - Idle의 고개 돌림(8.6초 중 몇 초 동안 약 40°)도 이동 중에 그대로 나온다.
    - `Fire`: 쏠 때마다 `Fire` 트리거로 Firing Rifle(0.27초)을 처음부터 재생한다. 연사 중에는 계속 다시 시작해 총을 든 자세가 유지된다. 끝나면 0.2초에 걸쳐 `Hold`로 돌아간다.
    - `Reload`: `Reload` 트리거로 Reloading(3.3초)을 재생한다. 레이어 기본 가중치가 0이므로 `PlayerBody`가 장전하는 동안 가중치를 1로 올린다(0.15초에 걸쳐). 장전이 0.15초 남으면 원래 가중치로 내린다(`PlayerBody.ActionTargetWeight`). `ReloadSpeed` = 클립 길이 ÷ 총의 `reloadSeconds`라 장전 시간에 맞춰 끝난다(Rifle 2.2초면 1.5배). 끝나면 `Hold`로 돌아간다.
    - 두 트리거가 같은 프레임에 오면 Reload가 이긴다. 장전 중에는 총이 쏘지 않으므로 Fire가 장전을 끊지 않는다.
    - `CrouchHold`: `Crouch`가 켜지면 `Hold` 대신 엄폐 자세의 상체(`Crouch Move` 트리)를 재생한다(0.25초, 돌아올 때 0.2초). 이 상태가 없으면 `Hold`의 선 상체가 앉은 다리 위를 덮는다.
    - 모든 상태의 Write Defaults는 꺼져 있다.
  - 양팔 조준 IK(`ArmAim`)
    - `Actions` 레이어의 IK Pass가 호출하는 `OnAnimatorIK`에서 양손 목표를 전달한다. 정지·걷기·달리기 중 발사에 성공하면 `Fire` 상태와 함께 IK가 적용된다. 가슴과 척추는 애니메이션 포즈를 따른다.
    - 처음 `Hold` 자세에서 양손의 위치와 회전을 읽어 조준선 방향에 맞춰 목표를 함께 돌린다. 손 목표가 팔 길이를 벗어나면 두 손의 간격을 유지하며 몸쪽으로 당긴다. 그래도 닿기 어려우면 양쪽 보정 강도를 함께 낮춘다.
    - `PlayerBody`의 `Arm Aim Weight`는 0~1이며 기본값은 1이다. `Fire`에서는 반동을 살리기 위해 설정값의 80%를 적용한다. 엄폐에서 일어서는 동안에도 같은 80%를 적용해, 첫 발 전에 총이 벽 위로 올라온다(`ArmAim.RaisedWeight`). `Hold`로 돌아가는 전환에서 보정이 사라지고, 장전 중이거나 조준점이 없을 때는 보정 강도가 0이다.
    - `Character.prefab`의 `T-Pose → Arm IK Targets`는 조준을 따라 도는 틀이고, 그 아래 `Right/Left Hand IK Target`이 양손 목표다. 캐릭터는 총을 들고 있지 않다.
    - **무기 원점 규칙**: 모든 무기 프리팹은 원점(0,0,0)이 오른손 그립이다. 정확히는 손이 권총 손잡이를 쥐었을 때 손목의 IK 지점이다. +Z가 총구 쪽, +Y가 위다. 모델이 다른 축으로 들어오면(K17 FBX는 총구가 −X) 자식 `Model`/메시를 돌리고 옮겨 맞춘다.
    - 오른손 목표(`Right Hand IK Target`)는 **캐릭터의 것**이다. 무기를 손에 들면(`ArmAim.Hold`) 무기를 틀 안에서 오른손 목표 위치에, 틀과 같은 축으로 붙인다. 그래서 길이와 탄창이 달라도 모든 총이 손의 같은 곳에 온다. 오른손 자세(위치·회전)를 고치려면 `Character.prefab`의 목표를 편집한다.
    - 왼손은 **무기가** 정한다. 무기의 `Left Hand IK Target`(원점, 즉 오른손 기준 위치·회전)을 틀 안의 왼손 목표로 옮긴다(`ArmIkTargets.GripLeft`). 왼손 위치를 고치려면 무기 프리팹의 이 마커를 편집한다.
    - Scene 뷰 Gizmos에서 오른손은 주황, 왼손은 하늘색이다. Play 모드에서 `Arm Aim → Preview Pose`를 켜면 발사 없이 손 자세를 확인할 수 있다.
    - 무기 프리팹: `Assets/Weapons/Prefabs/K17.prefab`(플레이어 기본), `Rifle.prefab`(모형).
      - K17 원점은 손잡이 가운데(모델 x 0.135)에서 5.3 cm 뒤, 총열 축에서 8.6 cm 아래다(Rifle의 손목·손잡이·총열 관계를 그대로 옮김). 모델은 (0.016, −0.128, 0.188)에 Y 90° 회전.
      - 같은 관계에서 K17 총구는 (0.009, 0.082, 0.538), 왼손은 총열 덮개 위 (−0.048, 0.032, 0.374)다.
      - Rifle은 부품 전체를 옛 오른손 목표만큼(−0.207, 0.072, −0.175) 옮겼다. 총구는 (0.009, 0.086, 0.686), 왼손은 (−0.048, 0.008, 0.365)다. 손에 든 모습은 이전과 같다.
    - 목표는 틀의 자식으로 두고 무기의 자식으로 두지 않는다. 무기는 LateUpdate에서 스스로 손을 따라 움직이므로, 목표가 무기를 따라가면 다음 프레임 IK가 틀어진다.
    - 무기(`HeldGun`)는 오른손을 따라간다. 조준하지 않을 때는 오른손 뼈의 `Rifle Carry Socket`(캐릭터 쪽 데이터, `ArmAim.carrySocket`) 방향으로 들고, 사격 중에는 총열의 +Z가 조준 방향으로 돌아가며 양손 목표의 위치 가중치는 최대 1이 된다. 손목 회전에는 사격 클립이 일부 남는다.
  - 새 동작(예: 던지기, 근접 공격)은 Actions에 상태와 트리거를 더하고, `PlayerBody`에 트리거를 거는 메서드를 둔다. 다리까지 바꿔야 하는 동작(구르기, 죽음)은 별도 레이어나 Locomotion 쪽 상태로 넣는다.
  - `MainCharacterSetup`은 컨트롤러 에셋을 지우지 않고 비운 뒤 다시 채운다. GUID가 그대로라 프리팹 연결이 유지된다.
  - `Planting Day → Update Main Character Locomotion Clips`는 구르기·사망·엄폐 클립과 관련 상태·전환을 기존 컨트롤러에 갱신한다. 레이어 가중치는 바꾸지 않는다. 이미 설정된 클립은 프레임 범위(예: 구르기 끝 프레임 55)를 유지하고, 새 클립만 전체 길이로 가져온다.
- 총구: 손에 든 무기의 `Muzzle`. 무기 모델이 없으면(캡슐, 비휴머노이드) 몸체 위 1.4 m·앞 0.7 m(모델), 1.1 m·0.45 m(캡슐)로 어림한다.

### 가려졌을 때 실루엣

플레이어가 지붕·벽·나무 같은 물체에 가려지면, 가려진 부분만 하늘색 실루엣으로 보인다. 코드 없이 렌더러 설정으로 그린다.

- 레이어: 플레이어는 `Player` 레이어(6번, `Layers.PlayerName`)에 있다.
  - `PlayerCharacter.prefab`의 모든 오브젝트가 이 레이어다.
  - Play 중에 만들어지는 부품도 몸의 레이어를 물려받는다. `PlayerBody.Build`가 모델·배낭·캡슐 몸을, `PlayerBody.Hold`가 손에 든 총을 `Layers.Set`으로 같은 레이어에 둔다.
  - 반투명 줄(조준선, 재장전 링)은 레이어와 관계없이 불투명 큐만 그리므로 실루엣이 생기지 않는다.
- 렌더러 기능: `PC_Renderer`와 `Mobile_Renderer`에 URP Render Objects 기능 두 개가 이 순서로 있다. 둘 다 불투명 다음(AfterRenderingOpaques)에 `Player` 레이어의 불투명 물체만, `Player Silhouette.mat`(`Assets/Map Resources/Effects/`)으로 덮어 그린다.
  - `Player Silhouette Mask`(패스 0): 색은 쓰지 않고, 플레이어가 보이는 픽셀에 스텐실 비트 4를 표시한다. 자기 팔이나 총이 몸 앞에 있을 때 그 뒤의 몸이 실루엣이 되지 않게 한다.
  - `Player Silhouette`(패스 1): 앞에 물체가 있고(ZTest Greater) 스텐실이 표시되지 않은 픽셀에 실루엣을 그린다. 그린 픽셀에도 표시를 남겨, 가려진 부분이 겹쳐도 한 번만 칠한다.
- 셰이더 `Planting Day/Player Silhouette`(`Runtime/Player/PlayerSilhouette.shader`)
  - `_MinGap`(기본 0.4 m): 정점을 자기 시선을 따라 카메라 쪽으로 이만큼 당겨서 깊이를 비교한다. 화면 위치는 그대로이고, 플레이어보다 이 거리 넘게 앞에 있는 물체만 가린 것으로 친다. 발치의 풀이나 땅에는 실루엣이 생기지 않는다. 깊이 텍스처를 읽지 않는다.
  - 색 `_Color`(알파가 세기), 안쪽 채움 `_Fill`(0.3), 가장자리 밝기의 날카로움 `_RimPower`(2). 가장자리일수록 진하다.
- 비용: 플레이어 메시를 두 번 더 그린다(색 없는 마스크 1번, 반투명 실루엣 1번). CPU 계산은 없고, 지형·건물 셰이더는 바뀌지 않는다.
- 끄려면 렌더러 에셋에서 두 기능을 끈다. 몬스터도 보이게 하려면 그 프리팹을 같은 레이어에 두거나, 기능의 레이어 마스크에 다른 레이어를 더한다.

## 사격

- 왼쪽 클릭(누르고 있으면 총의 연사 속도대로)으로 커서 쪽에 쏜다.
  - `Player` 인스펙터의 `Weapon`에 무기 프리팹(`HeldGun`)을 넣는다. 비우면 모델 없는 기본 총이다. Start에서 `PlayerBody.Hold`가 프리팹을 Instantiate해 손에 들게 한다. `player.Weapon = 다른 프리팹`으로 바꾸면 손의 모델이 바뀌고 탄창이 가득 찬 새 총이 된다.
  - 무기 프리팹(`HeldGun`)의 필드: `definition`(총 스펙, `GunDefinition`), `bullet`(쏘는 총알 프리팹, `BulletModel`. 비우면 기본 총알), `muzzle`(발사 위치), `leftGrip`(왼손 IK 목표. 오른손은 원점), `muzzleFlash`(Point Light), `flashSeconds`(섬광 시간, 0.055초).
  - 탄은 무기의 `Muzzle`에서 조준점으로 날아간다. 조준점이 없으면 플레이어 전방으로 쏜다. 발사에 성공할 때마다 `Muzzle`의 Point Light가 켜진다.
  - 플레이어 쪽 총 상태(런타임 `Gun`, 손에 든 모델, 섬광 틱)는 `PlayerWeapon`(`player.Loadout`)이 갖는다.
  - 커서가 몬스터를 가리키면 몬스터의 가운데를, 땅을 가리키면 땅에서 0.5 m 위를 겨눈다.
  - 허공이면 커서 광선 위, 몸체에서 사거리만큼 떨어진 점을 겨눈다.
  - **조준 흔들림**(`AimSway`): 커서에서 조금 떨어진 흔들린 점을 겨누고 쏜다. 크로스헤어는 커서에 그대로 있고, 조준선(`GunSights`)이 흔들린 점을 가리킨다. 조준선 방향으로 탄이 간다. 클릭으로 하는 다른 동작(Ctrl+클릭 경로, 충격파)은 원래 커서 자리를 쓴다.
    - 떠도는 폭 = `moveSway` × (속도 / 최고 달리기 속도)^1.3 × (엄폐 중이면 `coverSteadiness`). 서 있으면 떠돌지 않는다. 펄린 노이즈로 천천히 떠돌고(`wanderFrequency`), 상태가 바뀌면 `followRate`로 따라간다.
    - 쏠 때마다 총의 `aimKick`만큼 사격선(화면에서 총구 → 커서)에 수직으로, 무작위로 왼쪽이나 오른쪽에 50~100% 크기로 튄다. 사격선을 따라서는 20%만 튄다. 엄폐 중이면 `coverSteadiness`배다. `recovery`/초로 지수 감쇠해 돌아온다.
    - 화면 위쪽으로 튀게 하지 않는 이유: 카메라가 땅을 내려다보므로 화면 위쪽은 같은 사격선의 더 먼 곳이라 탄 방향이 거의 바뀌지 않는다. 사격선에 수직으로 튀어야 탄이 그만큼 돌아간다.
    - 커서가 몬스터 위에 있으면 조준점은 몬스터 가운데다(`PlayerAim`). 흔들린 크로스헤어가 몬스터 실루엣 안에 있는 동안은 탄이 모두 가운데로 간다.
    - 단위는 화면 높이의 비율이다(1080p에서 0.01 ≈ 11 px). 기본값(`Player`의 `Aim Sway`): `moveSway` 0.045(달리기 최고 ≈50 px), `coverSteadiness` 0.35, `recovery` 7, `wanderFrequency` 0.9 Hz, `followRate` 6.
    - 그래서 서 있으면 반동만 있고, 걷기 < 달리기 순으로 흔들리며, 엄폐 중에는 덜 흔들린다. 연사하면 탄이 사격선 좌우로 퍼진다.
    - HUD에 `Aim: sway … px · kick … px · braced`가 나온다.
  - 조준선의 기준점은 캐릭터 중심축의 총구 높이다. 조준점 방향으로 1 m 떨어진 지점부터 선을 그리며, 간격은 `GunSights`의 `Guide Start Offset`으로 조정한다. 몬스터를 가리키면 끝이 빨개진다.
- **총**: 플레이어(무기 프리팹을 거쳐)와 포탑, 로봇은 같은 총 에셋을 든다. 에셋은 `Assets/Map Resources/Guns/`에 있다. 무엇을 쏘는지는 총 에셋이 아니라 든 쪽이 고른다: 무기 프리팹(`HeldGun.bullet`), 포탑(`Turret.bullet`), 로봇(`RobotSphereEnemy.bullet`)의 인스펙터에 총알 프리팹을 넣는다. 비우면 기본 총알이다.
  - 아래 이름은 인스펙터의 직렬화 필드다. 필드는 `private`이고 코드는 같은 이름의 대문자 프로퍼티(`MagazineSize`, `FireShock` 등)로 읽는다. 게임 코드는 공유 에셋을 고치지 않는다.
  - `FoliageShock`은 값이다. 바꾸려면 새로 만든다(`shock.WithOffset(offset)`).
  - `GunDefinition`(메뉴 Planting Day/Gun)
    1. 연사: `roundsPerMinute`.
    2. 충격파: `fireShock`(세기·반경·속도·감쇠·오프셋·유지). 한 발마다 총구 끝에서 시작한다. `offset`은 사격 방향 기준(x 오른쪽, y 위, z 총열 앞쪽) 미터로 시작점을 옮긴다. 동시에 4개까지이고, 자리가 차면 가장 먼저 끝날 충격파를 밀어낸다. `fireGrassShock`(절차적 잔디, 기본 세기 0.7, 12 m/s, 폭 0.8 m, 반경 3 m, 유지 0.25초)은 같은 지점에서 시작한다. 유지를 발사 간격보다 길게 두면 연사 동안 잔디가 눌린 채로 있다. 세기 0이면 끈다.
       - 총구 충격파 `fireDistortion`(`MuzzleDistortionSettings`): 한 발마다 총구에서 `forward` m 앞을 중심으로 찢어진 폭발 껍질 모양의 굴절이 터졌다가 `seconds` 안에 사라진다.
         - 모양: 둘레를 따라 반지름·두께·세기가 들쭉날쭉하고(`ragged`, 0이면 둥근 링, 1이면 가장 찢어짐), 끊긴 덩어리 사이에 빈틈이 있고, 안쪽은 아지랑이처럼 일렁인다. 사격 방향으로 더 멀리, 뒤로는 덜 뻗는다(카메라를 향해 쏘면 둥글어짐). 발마다 무작위 값으로 모양이 다르다.
         - 시간: 나타나는 순간 최종 크기의 35%·세기 절반이고, 수명의 12% 안에 최대 세기가 된 뒤 빠르게(제곱) 사라진다. 크기는 처음에 빠르게, 끝에서 느리게 커진다.
         - `strength`는 화면을 바깥으로 미는 거리(m), `radius`는 다 퍼졌을 때 반지름(m), `width`는 반지름 대비 두께. 세기 0이면 끈다.

         | 총 | 세기 | 반지름 | 시간 | 두께 | 앞 | 찢어짐 |
         | --- | --- | --- | --- | --- | --- | --- |
         | Rifle(K17도 같은 정의) | 0.1 m | 0.5 m | 0.11초 | 0.3 | 0.1 m | 0.75 |
         | Turret MG | 0.06 m | 3 m | 0.07초 | 0.32 | 0.08 m | 0.7 |
         | Robot Blaster | 0.16 m | 0.5 m | 0.16초 | 0.28 | 0.15 m | 0.85 |

       - 그리기: 셰이더 `Planting Day/Muzzle Distortion`(`Runtime/Effects/MuzzleDistortion.shader`)이 카메라를 향한 쿼드에 URP Opaque Texture를 밀어서 다시 그린다. 정점 단계에서 카메라를 향하게 하므로 카메라보다 한 프레임 늦지 않는다. 앞에 있는 물체는 효과를 가리고(깊이 테스트), 깊이 텍스처를 확인해 효과 안으로 끌려 들어가지 않는다. 앞쪽으로 뻗는 모양이 들어가도록 쿼드는 반지름의 1.9배다. 머티리얼 값 `_Stretch`(앞으로 뻗는 정도 0.35)와 `_Body`(안쪽 아지랑이 0.35)는 머티리얼 에셋에서 바꾼다. 투명 큐보다 조금 앞(`Transparent-10`)에 그려 총알 트레일과 불꽃이 위에 남는다. 파이프라인에 Opaque Texture가 없으면(Mobile) 그리지 않는다. PC 파이프라인은 굴절 부분이 흐려지지 않게 Opaque Downsampling을 None으로 두었다.
       - `hold`(초, 기본 0): 쏜 뒤 풀이 처음 눕는 자세에서 머무는 시간. 연사 간격보다 길게 두면, 연사하는 동안 새 충격파를 만들지 않고 하나를 이어 가며(시작점은 가장 최근 발로 옮김) 풀이 누운 채로 있다. 사격이 멈추면 한 번 되튀며 일어난다. 눌린 동안에는 잎 떨림이 커지지 않고 오히려 줄어든다. 0이면 발마다 따로 흔들린다.
    3. 반동과 퍼짐: 사수를 밀지 않는다. 플레이어의 조준은 `aimKick`(화면 높이 비율, 0.015 ≈ 16 px)만큼 사격선 좌우로 튄다(조준 흔들림 참고). 포탑과 로봇은 `aimKick`을 쓰지 않는다. `spread`(도, 0~30)는 탄 퍼짐이다. 탄마다 조준에서 최대 그 각도까지, 원뿔 단면 위 고른 분포로 무작위로 벗어난다(`Gun.Scatter`). 0이면 조준 그대로 날아간다. 모든 사수에 같이 적용된다.
       - 카메라 떨림 `recoilShake`(`RecoilShakeSettings`): 한 발마다 플레이어 카메라에 흔들림(`trauma`, 0~1)을 더한다. 총구에서 플레이어까지 거리 d에 따라 `(1 - d/range)²`배로 줄고 `range` m 밖에서는 없다. 플레이어 자기 총은 총구가 바로 옆이라 거의 그대로 느낀다. `kick` m만큼 카메라를 사격 반대 방향으로 밀었다가 되돌린다. trauma 0이면 끈다.

         | 총 | trauma | range | kick |
         | --- | --- | --- | --- |
         | Rifle(K17도 같은 정의) | 0.22 | 6 m | 0.05 m |
         | Turret MG(가장 강함) | 0.4 | 16 m | 0.12 m |
         | Robot Blaster | 0.3 | 8 m | 0.06 m |

       - 흔들림 계산(`CameraShake`, 일반 C#): 흔들림은 더해지고(최대 1) 스스로 초당 `recovery`만큼 줄어든다. 보이는 양은 `trauma^power`라서 약한 흔들림은 더 약하게, 강한 흔들림은 크게 보인다. 부드러운 노이즈로 시점의 상하·좌우(`maxAngle`, 둘을 합친 회전이 이 값을 넘지 않음)와 기울기(`maxRoll`), 위치(`maxOffset`)를 흔든다. 한계는 `GameCamera`의 `shakeTuning`(기본 회전 최대 1°, 기울기 최대 1°, 12 cm, 22 Hz, 1.4/초, power 1.5, 밀림 복귀 16/초)이다.
       - 연결: `ProjectileManager.Fire(gun, …)`가 `GunFired(총, 총구, 방향)` 이벤트를 낸다. 플레이어가 카메라를 만들 때 `RecoilShakeListener`가 이를 구독하고 `ICameraShake`(GameCamera)에 알린다. 포탑은 1000 rpm이라, 가까이 가면 흔들림이 쌓여 거의 최대가 된다(Hillside에서 4.8 m: 0.7~0.97, 시점은 최대 1°). 스폰 지점(약 10 m)에서는 0.1 이하다.
    4. 무게: `weight` kg. 이동 속도 × `1 − 0.04·kg`(최소 0.4), 회전 속도 × `1 / (1 + 0.05·kg)`.
    5. 탄창: `magazineSize`발(0이면 탄창 없음, 무한), `reloadSeconds`초 장전.
       - 마지막 발을 쏘면 바로 장전을 시작한다. 빈 탄창으로 방아쇠를 당겨도 장전을 시작한다.
       - R로 언제든 장전한다. 탄창이 가득 찼거나 이미 장전 중이면 무시한다.
       - 장전 중에는 쏘지 못한다. 끝나면 탄창이 가득 찬다.
       - `Gun.ReloadStarted(seconds)`와 `ReloadFinished` 이벤트. 플레이어는 시작 이벤트로 장전 애니메이션을 튼다. 마지막 탄이 장전을 시작하면 그 발의 사격 자세(Fire 트리거)는 걸지 않는다. Actions 레이어의 Any State → Fire 전이가 장전 클립을 끊기 때문이다(`PlayerBody.FireRestartsPose`).
  - 총알 프리팹(`BulletModel`, `Assets/Weapons/Bullets/`): 겉모습과 탄 스펙 참조를 갖는다. 프리팹은 +Z가 나는 방향이고 콜라이더를 두지 않는다(있으면 복사본에서 끈다).
    - `definition`: 탄 스펙(`ProjectileDefinition`). 비우면 기본 탄(데미지 1, 관통 0, 45 m/s, 70 m).
    - `body`: 몸체 렌더러. 착탄하면 숨는다.
    - `trail`: `TrailRenderer`. 머티리얼, 폭, `Time`(궤적이 남는 시간, 궤적 길이는 속도 × Time)을 프리팹에서 정한다. 착탄 뒤 `Time`만큼 남았다가 풀로 돌아간다.
    - `sparkColor`: 탄 스펙에 효과표(`impacts`)가 없을 때 맞힌 자리 구 불꽃의 HDR 색.
    - 기본 프리팹: Rifle Bullet(몸체 0.035 × 0.6 m, 트레일 0.028 m·0.06초, 주황), Heavy Bullet(몸체 0.046 × 0.78 m, 트레일 0.052 m·0.06초, 진한 주황). 몸체는 Lit에 HDR emission(`… Body.mat`), 트레일은 가산 혼합 URP Particles/Unlit(`… Trail.mat`)이다. `BulletModel.Create`로 같은 모양을 코드로 만들 수 있다.
  - `ProjectileDefinition`(메뉴 Planting Day/Projectile): `damage`, `penetration`, `penetrationDamageKeep`, `speed`, `range`, 착탄 충격파 `impactShock`, 근처 몬스터를 놀라게 하는 `startleRadius`, 맞은 자리의 모습 `impacts`(`ImpactSet`, 아래 "피격 효과". 비면 총알 프리팹의 `sparkColor` 구 불꽃). 몸체와 트레일은 총알 프리팹이 갖는다.
  - 런타임: 사수는 `IGunHolder`(`transform`)를 구현하고, `Gun`(총 스펙과 총알 프리팹, `new Gun(definition, holder, bullet)`)을 들고 매 프레임 `Tick`, 쏠 때 `TryFire(world, muzzle, aim)`을 부른다. `Gun`이 연사 간격, 탄창과 장전을 처리하고 `world.Projectiles.Fire`에 총알을 넘긴다. `Ammo`, `Reloading`, `ReloadProgress`로 상태를 읽는다.
  - 기본 에셋: Rifle(500 rpm, 충격파 5·2 m·45 m/s, 조준 반동 0.015, 퍼짐 0, 4 kg, 탄창 30발·장전 2.2초), Turret MG(탄창 없음, 1000 rpm, 충격파 5·10 m·45 m/s·감쇠 0.5·유지 0.45초, 퍼짐 3°(20 m에서 약 1 m, 50 m에서 약 2.6 m), 15 kg). Robot Blaster는 퍼짐 0. 탄 스펙: Rifle Bullet(데미지 1, 45 m/s, 70 m), Heavy Bullet(데미지 2·관통 1·감쇠 0.6·60 m/s·80 m). 연결: K17·Rifle 무기 프리팹과 로봇은 Rifle Bullet, Hillside의 House Turret은 Heavy Bullet.
- **비행**: 총알(`Bullet`)은 매 틱 스스로 이동 구간을 레이캐스트해 가까운 것부터 본다. 맞힘과 빗나감은 `ProjectileManager`에 알린다.
  - 사수 자신의 콜라이더, 이미 맞힌 대상, 같은 팀은 건너뛴다.
  - 다른 팀의 살아 있는 `IDamageable`은 데미지를 받는다. 관통이 남아 있으면 데미지가 줄어든 채로 지나간다.
  - 그 밖의 것(지형·건물·포탑)에서는 관통과 상관없이 멈추고, `startleRadius` 안의 몬스터를 1.5초 달아나게 하며, 작은 착탄 충격파를 낸다(0.25초에 한 번).
  - 맞은 자리의 모습은 아래 "피격 효과"를 따른다. 대상은 자기 피격을 직접 보여 주고, 그 밖의 것에는 탄이 재질을 판단해 보여 준다.
- **겉모습**: 한 발마다 총알 프리팹의 복사본이 날아간다. 복사본은 `Projectiles` 루트 아래에 프리팹별 풀로 다시 쓴다. 기본 프리팹의 몸체는 HDR emission이라 블룸이 걸린다. 효과표가 없는 탄의 불꽃 효과표(`sparkColor` 하나)는 프리팹마다 한 번 만든다. 프리팹이 없을 때의 기본 총알(`ProjectileManager.DefaultBullet`)은 월드가 코드로 한 번 만든다. 카메라는 포스트 프로세싱을 켠다.

## 피격 효과

맞은 자리의 모습은 **탄 종류 × 맞은 재질**로 정한다. 둘은 재질(`SurfaceDefinition`)에서 만난다.

- **재질** `SurfaceDefinition`(메뉴 Planting Day/Surface): 흙, 돌, 나무, 금속, 살 같은 정체성과 기본 효과 `defaultImpact` 하나만 갖는다. enum이 아니라 에셋이라 새 재질은 에셋 하나를 더하면 된다.
- **효과** `ImpactEffect`(추상 ScriptableObject): `Play(IImpactView, in Impact)` 하나. 종류마다 클래스다.
  - `ParticleImpact`(메뉴 Planting Day/Impact/Particles): 파티클 프리팹을 한 번 재생. `scale`, 튕긴 맞음의 크기 비율 `glancingScale`(0.6).
  - `FlashImpact`(…/Flash): 색 구 불꽃. HDR `color`, `size`(0.5 m), `glancingScale`(1.1).
  - `ImpactEffectList`(…/List): 여러 효과를 함께.
  - 데칼, 소리 같은 새 종류는 새 서브클래스로 더한다. 기존 코드는 바꾸지 않는다.
- **한 번의 맞음** `Impact`(값): `Point`, `Normal`, `Direction`(들어온 방향), `Glancing`(도탄). `Facing`은 맞은 면의 법선, 법선이 없으면 맞은 방향의 반대(쏜 쪽), 둘 다 없으면 위다. 파티클의 앞(+Z)이 이쪽을 향한다(팩 효과도 법선 기준으로 만들어졌다).
- **탄의 효과표** `ImpactSet`(메뉴 Planting Day/Impact Set): 재질별 항목 `entries`와 기본 효과 `fallback`. `ProjectileDefinition.impacts`가 참조하고, 여러 탄이 함께 쓸 수 있다.
  - `On(재질)`의 순서: 표의 그 재질 항목 → 재질의 `defaultImpact` → 표의 `fallback` → 없음.
  - 그래서 표에는 그 탄만 다른 재질만 적는다. 나머지는 재질의 기본 효과를 따른다.
  - `ImpactSet.Show(표, 재질, view, impact)`: 고르고 재생한다. 표가 없으면(발차기) 재질의 기본 효과다.

### 경로 1: 대상에 맞았을 때 — 탄 정보를 대상에 넘긴다

- 탄은 `DamageInfo`에 자기 효과표(`Impacts`)와 맞은 면의 법선(`Normal`)을 담아 `IDamageable.TakeDamage`로 넘긴다. 탄은 아무것도 그리지 않는다.
- 대상이 자기 재질로 고른다. 보통 `ImpactSet.Show(damage.Impacts, 내 재질, World.Effects.Impacts, damage.Impact)`다. 대상은 상태에 따라 전혀 다른 효과를 낼 수도 있다(예: 방패를 든 몬스터).
  - `Monster`: 정의의 `surface`.
  - 플레이어 히트박스(`PlayerProjectileTarget`): `Player`의 `bodySurface`(Hit 항목, `PlayerCharacter.prefab`은 Flesh). 체력은 아직 없다.
- 대상에서 튕긴 도탄은 대상이 이미 보여 줬으므로 따로 그리지 않는다.

### 경로 2: 대상이 아닌 것에 맞았을 때 — 탄이 스스로 재질을 판단한다

- 탄(`Bullet`)은 땅, 벽, 배치물, 포탑에 맞으면 `ISurfaceProbe.SurfaceAt(맞음)`(`World.Surfaces`)으로 재질을 정하고, 자기 효과표의 효과를 낸다. 튕기면 `Glancing`이다.
- `WorldSurfaces`는 규칙(`ISurfaceRule`)을 차례로 묻는다. 새 판별 방법은 규칙 클래스 하나를 더하면 된다.
  1. `MarkerRule`: 콜라이더나 그 부모의 `SurfaceMarker` 컴포넌트.
  2. `PhysicsMaterialRule`: 콜라이더의 물리 재질 → 카탈로그.
  3. `RoadRule`: 맞은 것이 길(`MapRoad`)이면 길의 `Surface` 레이어 → 카탈로그.
  4. `TerrainRule`: 지형이면, 맞은 점이 땅보다 0.3 m 넘게 높을 때 지형 나무(나무 콜라이더도 지형 콜라이더로 맞는다) → 카탈로그의 `terrainTrees`. 아니면 가장 강한 레이어(`GroundProbe.DominantLayer`) → 카탈로그.
  5. 아무것도 없으면 카탈로그의 `fallback`.
- `SurfaceCatalog`(메뉴 Planting Day/Surface Catalog): 지형 레이어 → 재질, 물리 재질 → 재질, 지형 나무 재질, 기본 재질. `Game World.prefab`의 `effectSettings.surfaces`가 참조한다. 월드는 카탈로그가 바뀌면 `WorldSurfaces`를 새로 만든다.

### 에셋 (`Assets/Map Resources/Impacts/`)

- `Surfaces/`: Soil, Stone, Wood, Metal, Flesh. 각자 기본 효과는 `Effects/<재질> Hit.asset`(`ParticleImpact`)이다.
- `Effects/Impact <재질>.prefab`: ParticlePack의 Sand, Stone, Wood, Metal, Flesh Impacts에서 `HitEffect`를 복사해 만들었다. 원본 팩은 그대로다.
  - 한 번만 터진다: 반복과 playOnAwake 끔, 루트는 초당 방출 대신 시작 때 보이지 않는 파티클 1개(그 파티클이 생길 때 Birth 서브 이미터인 자식들이 터진다).
  - 루트의 방출 모양(0.75 m 반구)을 꺼서 맞은 점에서 터진다.
  - 프리팹 루트의 스케일은 게임에서 쓰이지 않는다. 풀이 인스턴스의 스케일을 `ParticleImpact.scale`(도탄이면 `glancingScale`을 곱함)로 덮어쓴다. 크기는 그 값과 각 파티클 값으로 맞춘다.
  - 크기 계산을 Hierarchy로 해서 `ParticleImpact.scale` 하나로 전체 크기가 바뀐다.
  - 자식의 재생 시간과 루트 수명(1초)은 원본 그대로다. 흙·돌 먼지와 나무 조각은 재생 시간에 걸친 방출 곡선으로 나와서, 줄이면 거의 나오지 않는다.
  - `Impact Metal.prefab`은 전의 `Monster Hit Metal.prefab`을 옮긴 것이다(GUID 그대로). 자식은 `Sparks`(루트의 Birth 서브 이미터), `Dust`, `Decal`(직접 다시 넣은 것, 루트와 함께 재생)이다.
    - `Decal`(총알 자국)은 Local 시뮬레이션이고 인스턴스가 대상에 붙지 않아, 움직이는 로봇에 맞으면 3초 동안 공중에 남는다.
    - `Sparks`: 가늘고 길게 직선으로 뻗는 불꽃. Stretched Billboard(Speed Scale 0.025, Length Scale 3, Camera Scale 0), 수명 0.15~0.3초, 속도 10~18, 크기 0.1~0.16, 중력 0, World, 원뿔 25°·반지름 0.02, 버스트 15~25개. 크기는 수명 45%까지 유지하다 0으로, 색은 흰 노랑 → 주황 → 어두운 주황(끝에서 투명). 트레일, 충돌, 라이트는 쓰지 않는다. 최소 화면 크기 0.006으로 멀리서도 1픽셀 아래로 깜빡이지 않는다.
    - Stretched Billboard의 길이는 `크기 × Length Scale + 속도 × Speed Scale`(월드 m)이고, 파티클 뒤쪽으로 늘어난다. 텍스처(SparkParticle)의 타원은 쿼드 폭의 약 18%, 길이의 약 70%라 보이는 두께는 크기의 약 1/5이다.
    - 머티리얼 `Effects/Materials/Impact Metal Sparks.mat`: 팩의 `MetalSparks.mat` 복사본(팩 데모 MetalImpacts가 원본을 쓴다). URP Particles/Unlit, Transparent, Premultiply, Color Mode Multiply, 텍스처 그대로. Base #FFF2D0, Emission #FFB45C × −3 EV.
    - 색 주의: 이 셰이더는 파티클 버텍스 색을 선형 변환 없이 쓰고(감마 값이 선형으로 들어가 밝아진다), 발광은 버텍스 색·알파와 상관없이 더해진다. 게임은 ACES 톤매핑(+0.3 노출, 채도 −12)이라 밝은 값은 크림색 흰빛으로 모인다. 발광을 +2~3 EV로 두면 불꽃이 모두 흰색이 되어, 측정해 −3 EV로 낮췄다. 따뜻한 색은 Color over Lifetime이 낸다.
    - `Dust`: 스파크와 같은 위치·축(원뿔 32°, 반지름 0.05, 0.02 m 앞)에서 같은 순간에 분출된다. 스파크보다 느리고(4~9) 오래 간다(0.5~0.9초).
      - Limit Velocity: 한계 9에서 수명 12%에 5.4, 35%에 1.1로 떨어지는 곡선, Dampen 0.4, Drag 2. 0.2초에 약 1.3 m, 끝까지 약 1.8 m(스파크는 0.2초에 약 3.8 m).
      - Size over Lifetime 0.3 → 0.9(20%) → 1.5(50%) → 1.8, Start Size 0.4~0.8, 회전 0~360°, 중력 −0.05~0, World.
      - 색은 기존 주황 → 회색 그대로, 알파는 수명 50%까지 거의 유지하다 끝에서 0. Noise 0.3(수명 초반 0에서 커지는 곡선, 주파수 1.5).
      - 렌더러 Sorting Fudge 5: 스파크보다 먼저 그려져 스파크가 위에 보인다.
      - 머티리얼 `Effects/Materials/Impact Metal Dust.mat`: 팩의 `DustPuffParticle.mat` 복사본(원본은 흙·돌·나무 효과와 팩 데모가 쓴다). Particles/Lit, 알파 블렌드, 텍스처 그대로. 발광 0.32 회색 → 따뜻한 회색 (0.6, 0.56, 0.51), 그림자 받기 끔(포탑 그늘에서 검게 죽지 않게), 소프트 파티클 1 m → 0.3 m(땅 바로 위에서 덜 깎이게).
      - 시트(2×2, Grid)의 먼지는 칸의 약 40%만 차지하고 뒤 프레임일수록 옅다. 그래서 크기는 요청 기준(0.15~0.35)의 약 2.5배로 잡고, 프레임 곡선은 수명 70%까지 앞의 진한 두 프레임에 머물다 끝에 옅은 프레임으로 넘어가게 했다.
- `Surface Catalog.asset`
  - 돌(Stone): Broken Road, Cave African Rock…, Floor Tiles Underlayment, Forest European Broadleaf Detail Rock Rough 06·Rock Moss, Grassland African Ground Rock Rough 06·Gravel Fine 05, Gravel Road, Gravel, Mossy Riverbed, Road pbjh70, Roughcast Wall 레이어. 물리 재질 Rock, Gravel.
  - 나무(Wood): 물리 재질 Wood, 지형 나무.
  - 흙(Soil): 나머지 레이어(풀, 이끼, 진흙, 숲 바닥…), 기본 재질.
- 마커: Cover Wall(Stone), Foremans Cottage(Wood), 콜라이더가 있는 소나무 프리팹(`Assets/Art/Environment/Vegetation/Trees/Pines/`, Wood), Hillside의 House Turret(Metal).
- 탄 효과표(`Sets/`)
  - Rifle Rounds(Rifle Bullet: 플레이어와 로봇): 항목 없음, 기본은 Rifle Spark(Rifle Bullet의 불꽃 색). 재질마다 그 재질의 기본 효과가 난다.
  - Heavy Rounds(Heavy Bullet: 포탑): 금속에 맞으면 Heavy Metal Hit(금속 효과 + Heavy Spark 불꽃). 탄 종류마다 다르게 하는 예다. 기본은 Heavy Spark.

### 새 재질, 새 효과 더하기

- 새 재질: `SurfaceDefinition` 에셋을 만들고 기본 효과를 정한다. 지형 레이어나 물리 재질에서 오면 카탈로그에 넣고, 배치물이면 프리팹 루트에 `SurfaceMarker`를 붙인다. 대상이면 그 정의(예: `MonsterDefinition.surface`)에 넣는다.
- 탄 종류별 모습: 그 탄의 `ImpactSet`에 재질 항목을 더한다.
- 새 효과 종류: `ImpactEffect`를 물려받아 `Play`를 구현한다. 그리는 기능이 더 필요하면 `IImpactView`에 메서드를 더한다.

## 엄폐

낮은 벽 뒤에 자동으로 숨는다. 키는 없다.

- **벽**(`CoverWall`): 박스 콜라이더가 외곽과 높이(`CoverBox`)를 정하고, 탄과 시야도 막는다. 같은 오브젝트의 `MapNavActor`(Prop, 높이 1 m)가 Play 중에 그리드 칸을 닫는다. Start에서 씬 월드의 `Covers`에 들어간다(테스트는 `Join(world)`).
  - 프리팹: `Assets/Map Resources/Cover Wall.prefab`. 3 × 0.35 m, 땅 위 1 m(땅속 0.2 m), 회색 `Cover Wall.mat`.
  - `Planting Day/Create Cover Wall Prefab`이 프리팹을 다시 만든다.
  - `Planting Day/Place Cover Walls Near Player`는 플레이어 시작점 주변의 열린 땅에 4개를 놓는다. 맵 루트의 `Cover Walls` 아래에 두고, 다시 실행하면 바꾼다. 실행 후 씬을 저장한다.
  - Hillside: 시작점 (37.3, 59.7) 주변에 4개.
- **상태**(`PlayerCover`, 설정은 `Player`의 `Cover Settings`)

  | 설정 | 기본값 | 뜻 |
  | --- | --- | --- |
  | `reach` | 1 m | 몸 중심에서 벽면까지 이 거리 안이면 엄폐한다. 그리드가 벽면 0.4~0.6 m 앞에서 멈추게 한다. |
  | `leaveDot` | 0.5 | 이동 방향(단위 벡터) · 벽면 법선(벽에서 몸 쪽)이 이 값 이상이면 떠난다. 0은 벽 따라, 1은 곧장 멀어짐, 음수는 벽 쪽. 0.5는 30°다. |
  | `shuffleSpeed` | 1.97 m/s | 엄폐 중 벽 따라 걷는 속도로 요청하는 값. 실제 걸음은 클립 루트 모션이 정한다. 클립 속도보다 작으면 웅크린 대기가 섞인다. 벽 쪽으로 미는 성분은 버린다. |
  | `leftWalkTravel` | 45° | 왼쪽 웅크려 걷기 클립이 정면에서 왼쪽으로 기운 각도. 왼쪽으로 갈 때 몸을 이만큼 돌린다. |
  | `raiseSeconds` | 0.2초 | 방아쇠를 당긴 뒤 첫 발까지(일어서는 시간) |
  | `lowerDelay` | 0.6초 | 방아쇠를 놓은 뒤 다시 앉기까지 |
  | `crouchCenterHeight` | 0.55 m | 앉았을 때 `Center` 높이(적이 겨누는 곳) |

  - 가까운 벽이 있고 떠나는 방향이 아니면 엄폐한다. 서 있거나 벽 쪽으로 움직여도 엄폐한다. 떠나는 동안에는 같은 조건 때문에 다시 붙지 않는다.
  - 구르기와 경로 이동 중에는 엄폐하지 않는다.
  - 벽 끝을 지나면 끝면이 가장 가까운 면이 되어, 계속 가던 방향의 내적이 1이 되므로 떠난다.
- **앉아 있을 때**
  - 몸: `PlayerBody.Crouch(true)`가 Animator `Crouch`를 켠다. 이동은 웅크려 걷기 클립의 루트 모션이다.
  - 방향: 커서를 따르지 않고 벽을 향한다(`PlayerCover.FacingYaw`). 오른쪽으로는 몸이 벽을 향한 채 오른쪽 클립으로 걷는다. 왼쪽 클립은 앞-왼쪽 45°로 걸으므로, 왼쪽으로 갈 때는 몸을 45° 돌려 발걸음이 벽을 따르게 한다.
  - 판정: `Center`가 0.55 m로 낮아지고, 피격 캡슐은 높이 1.0 m·중심 0.5 m가 된다(서 있을 때 1.65 m·0.9 m). 로봇은 `Center`로 시야 레이캐스트를 하므로, 1 m 벽 뒤에서는 가려져 쏘지 않는다.
  - 총구가 벽보다 낮으므로 쏘지 않는다(`ReadyToFire`).
- **사격**
  - 방아쇠를 당기면 일어서고, 그동안 양손이 사격 자세를 잡는다. 0.2초 뒤 첫 발이 나간다. Play에서 잰 총구 높이는 첫 발 1.18 m, 이어서 1.41 m다.
  - 엄폐 중에는 반동으로 밀리지 않는다. 이전에는 2초 연사에 0.9 m 밀려 엄폐 범위를 벗어났다.
- **HUD**: `Cover: none` / `crouched, wall 0.7 m` / `up to shoot`

## 몬스터

- `MonsterDefinition`(메뉴 Planting Day/Monster)
  - `health`(4), `wanderSpeed`(2.4 m/s), `fleeSpeed`(5.5 m/s)
  - 모양 `shapes`(큐브·구·실린더·캡슐 중 무작위), 크기 `size`(0.8~1.2), 무작위 색의 채도·밝기
  - 피격: `surface`(몸의 재질 `SurfaceDefinition`. 맞으면 때린 것의 효과표에서 이 재질의 효과가 난다. 비면 때린 것의 기본 효과)
  - 드롭: `drops`(ItemDefinition 목록, 가중치로 고름. 비면 기본 Coin), `dropsPerKill`(2~4, 0·0이면 없음)
  - 에셋: `Assets/Map Resources/Monsters/Test Shape.asset`(Coin, Gem, Capsule Cell, 2~4개, 체력 4)
- 생성: 스폰 포인트의 영역 안 열린 칸에서만 난다(스폰 포인트 참고). 스폰 포인트가 없는 씬에는 몬스터가 없다.
- 기본 `Game World.prefab`의 몬스터 종류는 `Robot Sphere`다. 프리팹은 가져온 `robotSphere` 모델과 로봇 전용 Animator, 콜라이더, 블래스터를 사용한다.
- G 길찾기 그리드의 Blocking 모드에서는 살아 있는 몬스터의 위치가 호박색 칸으로 표시된다. 표시는 이동을 따라가며, 죽으면 사라지고 리스폰 위치에 다시 나타난다. 몬스터 위치는 통행 가능한 표식으로 등록한다.
- 로봇은 `homePlacement`에 설정된 집의 출입구 앞까지 Character 그리드 경로를 따라간다. Hillside의 목적지는 `Foremans Cottage`다. 멀리서는 접고 굴러가며, 플레이어가 가까워지면 펼쳐서 걷거나 대기한다. 총구는 이동과 별도로 플레이어를 추적하며 벽에 가려져 있으면 발사하지 않는다.
- 로봇의 탄이 플레이어에게 닿으면 피격 이펙트가 발생한다. 씬의 일반 트리거는 탄이 통과한다.
- 몬스터 피격 효과: 살아 있는 몬스터가 맞으면(총알, 발차기 모두) `Monster.TakeDamage`가 때린 것의 효과표(`DamageInfo.Impacts`)에서 자기 정의의 재질(`surface`) 효과를 골라 맞은 점에 낸다(아래 "피격 효과"). 방향도 법선도 없는 피해는 몸 중심에서 맞은 점 쪽을 향한다. 몸의 하얀 번쩍임은 그대로 난다. Robot Sphere와 Test Shape는 Metal이다.
- `Test Shape`는 기본 대체 몬스터로 사용할 수 있다. 그리드 위에서 임의의 열린 지점으로 걸어가며, 맞으면 하얗게 번쩍이고 찌그러진 뒤 쏜 쪽 반대로 달아난다.
- 죽으면: 처치 수와 `Killed` 이벤트, 조각 4개와 작은 불꽃. 몸은 사라지지 않고 그 자리에 **잔해**(`MonsterWreck`)로 남는다(아래 "인벤토리와 파밍"). 잔해가 사라진 뒤에야 스폰 포인트가 자기 간격대로 영역 안에서 되살린다. 포인트가 없는 몬스터(테스트)는 죽은 채로 남는다.
- 잔해 모양: 프리미티브 몬스터는 옆으로 쓰러지고 조금 눌리고 검게 탄다. 로봇(`RobotSphereEnemy.ShowWreck`)은 애니메이터를 멈추고 앞으로 기울어 가라앉으며, 어둡게 만든 머티리얼 복사본으로 바뀐다(처음 죽을 때 한 번 만듦). `Revive`가 원래대로 되돌린다. 새 `MonsterBehavior`는 `ShowWreck()`을 구현해야 한다.

## 스폰 포인트

맵에 놓아 "어디에서, 무엇이, 얼마나 자주" 나올지 정한다.

- **배치**: Hierarchy의 GameObject → Planting Day → Monster Spawn Point. Scene 뷰 가운데 아래 지면에 생기고, 선택한 오브젝트가 있으면 그 자식이 된다. Undo된다.
- **영역**: 오브젝트 위치가 중심인 사각형(`size`, m. x는 가로, y는 오브젝트 정면 방향). 오브젝트의 Y 회전을 따른다. 선택하면 Scene 뷰에서 네 변의 점을 끌어 크기를 바꾼다(반대쪽 변은 고정되고 오브젝트가 새 중심으로 옮겨진다).
- **기즈모**: 모든 포인트가 주황 외곽선, 옅은 면(클릭하면 선택), 정면 화살표, 이름·종류·빈도 라벨을 그린다. 선택하면 면이 진해지고 활성 반경 원이 보인다. Play 중에는 라벨에 살아 있는 수와 낸 수가 붙는다. Scene 뷰의 Gizmos 토글이 켜져 있어야 보인다.
- **인스펙터**(`MonsterSpawnPoint`)
  - `kinds`: `MonsterDefinition`과 가중치(2는 1보다 두 배 자주). 비면 Game World의 Monster Settings 종류. 가중치가 모두 0이면 같은 확률.
  - `initialCount`(2): 처음 활성이 될 때 한 번에 내는 수. `maxAlive`를 넘지 못한다.
  - `interval`(5초): 살아 있는 수가 `maxAlive`보다 적은 동안 한 마리씩 내는 간격. 자리가 빈 순간부터 센다.
  - `maxAlive`(4): 이 포인트의 몬스터가 동시에 살아 있을 수 있는 수.
  - `totalLimit`(0): 이 포인트가 내는 총 수(되살림 포함). 0이면 무제한.
  - `activationRadius`(0): 플레이어가 이 거리(수평) 안에 있을 때만 내고 시계도 흐른다. 0이면 항상.
- **위치**: 영역 안 무작위 점 중 `WorldGround.IsWalkable`인 곳(최대 12번 시도), 높이는 땅 높이. 못 찾으면 다음 틱에 다시 한다.
- **되살림**: 포인트가 낸 몬스터는 `Monster.Spawner`에 포인트를 기억한다. 죽어도 월드가 되살리지 않는다. 포인트가 간격이 되면 같은 종류의 몸 중 잔해가 사라진 것(`Monster.AwaitingRespawn`)을 영역 안 새 자리에서 `Respawn`하고, 없으면 새로 만든다. 잔해는 살아 있는 수에 들지 않으므로, 잔해가 서 있는 동안에도 새 몸이 나온다.
- **Game World와의 관계**: 월드는 몬스터를 스스로 내지 않는다. 스폰 포인트가 유일한 몬스터 출처이고, 포인트에 종류가 없으면 Game World의 `kinds`에서 고른다.
- **구조**: 빈도 규칙은 `SpawnSchedule`(장치·시간 없이 `Tick(dt, 살아 있는 수, 활성)` → 낼 수, `Record(낸 수)`), 영역 계산은 `SpawnArea`, 가중치 선택은 `SpawnKind.Pick(kinds, roll)`이다. 기즈모와 핸들은 `PWTA.Game.Editor`의 `MonsterSpawnPointEditor`에 있다.
- 설정은 포인트마다 다르므로 ScriptableObject 정의가 아니라 씬 컴포넌트의 직렬화 필드다(`Turret`, `CoverWall`과 같음). 런타임 상태는 포인트 안의 `SpawnSchedule`과 몬스터 목록이다.

## 포탑

- `Turret`: 씬에 놓는 고정 포탑이다. 월드가 시작할 때 씬의 포탑을 등록하고, 뒤에 시작한 포탑은 스스로 들어온다. `TurretManager`가 틱한다.
- Hillside에는 Foremans Cottage 동쪽 3 m에 "House Turret"이 있다(70.25, 8.87, 113.25). 머리 높이 4.2 m(`Create(…, mountHeight)`), Turret MG, 총알 Heavy Bullet.
- 대상: `World.CollectTargets(Team.Player)`가 준 적대 `ITarget` 중 땅 위 거리 `range`(50 m) 안에서 살아 있고 보이는 가장 가까운 것(지금은 몬스터). 죽거나, 범위를 벗어나거나, 가려질 때까지 쫓는다. 보인다는 것은 총구에서 대상 가운데로 쏜 레이캐스트에 자기 콜라이더를 빼고 처음 걸리는 것이 그 대상이라는 뜻이다.
- 처치 기록: 월드가 `IKillCredit.CreditKill`로 알려 준다(`Kills`).
- 조준: 머리(yaw)와 총열(pitch, −35~45°)을 초당 180° × 총 무게 비율로 돌린다. 몬스터 속도로 앞선 지점을 겨눈다. 총열이 닿지 않는 각도의 몬스터는 고르지 않는다.
- 사격: 겨눈 곳에서 2° 안이면 총의 연사 속도로 쏜다. 탄은 총의 `spread`만큼 퍼진다(Turret MG 3°). 대상이 없으면 머리가 천천히 돈다.
- `MapNavActor`가 Play에서 포탑을 그리드에 올려, 몸체와 몬스터가 포탑을 돌아간다.

## 아이템

- 아이템 하나는 `Item` 객체다. 움직임 셋(던져짐 → 휴식, 어느 쪽에서든 → 끌려감 → 획득)이 상태 객체이고, `Item.Tick`이 `Stays`·`Collected`·`Expired` 중 하나를 돌려준다. `ItemManager`는 그 결과로 세고 풀로 돌린다.
- 처치마다 그 몬스터 종류의 `dropsPerKill`개를 몬스터 가운데에서 둘레로 고르게 던진다. 수평 2~4 m/s, 위로 4~6 m/s, 회전.
- 중력으로 떨어져 튀고(수직 0.35배, 수평 절반), 느려지면 땅 위 8 cm에 떠서 흔들리며 돈다. 높이는 월드의 땅에서, 땅이 없으면 몬스터가 서 있던 높이에서 잡는다.
- 자석: 떨어진 지 `pickupDelay`가 지났고 어떤 수집기의 반경 안이면, 가장 가까운 수집기로 날아간다. 초당 30 m/s씩 빨라지고 최대 18 m/s. 한 번 끌리면 반경을 벗어나도 따라간다. 수집기가 사라지면 다시 떨어진다. 0.45 m 안에서 획득하고 작은 불꽃이 난다.
- 획득하면 수집기의 받는 쪽(`IItemReceiver`, 플레이어는 배낭 `PlayerInventory`)에 들어가고 수를 센다. 전체(`Collected` 종류별, `PickedUp`, `TotalValue`)와 수집기별(`ItemCollector.PickedUp`, `Value`), `ItemCollected(kind, position, collector)` 이벤트.
- 받는 쪽이 있는 수집기는 받을 자리가 있는 아이템만 끌어당긴다(`Accepts`). 배낭이 가득 차면 아이템은 바닥에 남고, 날아오는 중에 자리가 없어지면 다시 떨어진다. 받는 쪽이 없는 수집기(테스트)는 예전처럼 세기만 한다.
- `ItemCollector`는 만들 때 주인·가운데 오프셋·반경·받는 쪽을 받고 바뀌지 않는다. 반경을 바꾸려면 `RemoveCollector` 뒤 다시 `AddCollector`한다.
- 땅에 남은 아이템은 `lifetime`(기본 30초) 뒤 사라지고, 마지막 3초는 깜박인다.
- `ItemDefinition`(메뉴 Planting Day/Item)
  - 인벤토리: `displayName`(비면 에셋 이름), `description`(툴팁), `icon`(Sprite. 비면 UI가 모양과 색으로 그린다), `maxStack`(한 칸 최대 개수, 기본 10)
  - 수와 모양: `value`, `dropWeight`, `shape`, `size`, `color`, `emission`(HDR), `lifetime`
- 에셋(`Assets/Map Resources/Items/`, 아이콘은 `Items/Icons/`)

  | 에셋 | 이름 | 값 | 가중치 | 최대 스택 |
  | --- | --- | --- | --- | --- |
  | Coin | 코인 | 1 | 6 | 99 |
  | Gem | 보석 | 5 | 2 | 20 |
  | Capsule Cell | 캡슐 셀 | 10 | 1 | 10 |
  | Scrap | 고철 | 1 | 6 | 30 |
  | Bolts | 볼트 묶음 | 2 | 5 | 50 |
  | Battery | 배터리 | 4 | 3 | 10 |
  | Circuit Board | 회로 기판 | 6 | 2 | 10 |
  | Energy Core | 에너지 코어 | 25 | 0.5 | 3 |
  | Medkit | 구급상자 | 8 | 1.5 | 5 |
  | Ammo | 탄약 | 3 | 4 | 60 |

- 아이콘: Planting Day → Bake Item Icons(`ItemIconBaker`)가 각 아이템의 모양·색·발광을 128 px PNG로 구워 `icon`에 넣는다. 검은 배경과 흰 배경에 두 번 그려 투명도를 얻는다. `Items/Icons/` 밖의 손으로 넣은 아이콘은 덮어쓰지 않는다. 아이템 모양을 바꾸면 다시 실행한다.

## 인벤토리와 파밍

몬스터를 처치하면 그 자리에 잔해가 남고, 잔해를 클릭하면 오른쪽에 전리품 창, 왼쪽에 배낭 창이 뜬다. 창이 열린 동안에도 게임은 계속 진행된다.

- **도메인**(일반 C#, 장치·씬 없이 테스트)
  - `Inventory(capacity)`: 칸 배열. 바뀌면 `Changed`를 한 번 낸다. 바깥에서는 메서드로만 바꾼다.
    - `Add(item, n)`: 같은 아이템 스택부터 채우고, 그다음 빈칸에 넣는다. 들어가지 못한 수를 돌려준다. `RoomFor`, `CanAccept`, `CountOf`, `UsedSlots`.
    - `MoveTo(from, target, to, amount)`: 빈칸이면 옮기고, 같은 아이템이면 들어가는 만큼 합친다. 다른 아이템이면 스택 전체일 때만 맞바꾼다. 같은 인벤토리 안에서도 쓴다.
    - `QuickMoveTo(from, target, amount)`: 대상의 들어갈 자리에 넣고 나머지는 제자리에 둔다. `TakeAllInto(target)`, `RemoveAt`, `Clear`.
  - `ItemStack`(읽기 전용 값): `Item`, `Count`, `Room`.
  - `LootRoll(System.Random)`: `Fill(inventory, pool, stacks, maxPerStack)`. 칸 수를 넘지 않게 스택 수를 고르고, 아이템은 `dropWeight`로 고른다(모두 0이면 같은 확률). 같은 아이템이 두 번 나오면 한 스택으로 합쳐질 수 있다.
  - 계약: `IItemReceiver`(줍기가 들어갈 곳), `ILootable`(`Title`, `Contents`, `Center`, `Available`, `SetHighlighted`).
- **잔해**(`MonsterWreck`, 몬스터마다 하나, `MonsterManager`가 몬스터를 만들 때 붙임)
  - 몬스터 상태: 살아 있음 → 잔해(`Alive` 거짓, 켜져 있음, 서 있음) → 사라짐(꺼짐, `AwaitingRespawn`) → 스폰 포인트가 되살림.
  - 잔해는 움직이지 않고, 대상이 되지 않으며(`CollectTargets`, 조준, 킥은 살아 있는 것만), 총알은 통과한다.
  - 바닥에 고리(LineRenderer)가 표시된다. 커서가 올라가면 굵고 밝은 주황으로 바뀐다.
  - 끝나는 때: 전리품을 다 꺼냄, `wreckLifetime`이 지남, 잔해가 `maxWrecks`를 넘어 가장 오래됨, 몸이 되살아남. 끝나면 남은 아이템도 함께 사라진다.
- **플레이어**
  - `PlayerLooting`(`IPlayerCommandHandler`, `IClickClaimer`): 커서 레이를 따라 처음 걸리는 `ILootable`을 찾는다. 땅에 맞았으면 0.8 m 안의 잔해를 찾는다. 좌클릭하면 `reach` 안일 때 바로 연다. 멀면 `ApproachOrder`로 그 앞까지 걸어가 도착하면 연다. 이동 키나 구르기를 누르면 걸어가기를 취소한다. 열린 잔해는 거리 `reach`×1.5를 벗어나거나, 사라지거나, Esc를 누르면 닫힌다.
  - 클릭 가로채기: 커서가 잔해 위에 있거나 잔해에서 시작한 좌클릭을 누르고 있는 동안 `ClaimsClick`이 참이다. 이때 `Player`는 쏘지 않고, `PlayerFarming`은 밭을 건드리지 않는다.
  - `PlayerInventory`(`IItemReceiver`): 배낭 `backpackSlots` 20칸. 플레이어의 자석이 이것을 받는 쪽으로 쓴다. Tab 또는 I로 배낭 창을 열고 닫는다. 잔해가 열려 있으면 둘 다 닫는다.
  - Esc: `Player.Step`이 다른 무엇보다 먼저 `CloseWindows()`를 불러 두 창을 한 번에 닫는다(킥 중에도). 창이 열려 있었으면 그 Esc는 경로 취소로 가지 않는다. 창이 닫혀 있을 때의 Esc만 경로와 걸어가기를 취소한다.
  - 창이 열린 동안(배낭이 보이는 동안)은 조준과 사격이 꺼진다: 조준 광선이 없고(`CursorScreen` null, 크로스헤어 대신 시스템 커서), 방아쇠가 당겨지지 않으며, 몸은 이동 방향을 본다. 카메라는 커서 쪽 앞보기를 그 자리에 둔다(`GameCamera.HoldLook`). 이동, 구르기, Ctrl+클릭 경로, 다른 잔해 클릭은 그대로다.
  - `Player`는 `IHudArea` 부품(`GameHud`, `FarmHud`, `InventoryScreen`) 중 하나라도 화면 점을 덮으면 클릭을 월드로 보내지 않는다. 창 위의 클릭은 쏘지 않는다. 창 밖에서는 이동과 사격이 그대로다.
- **UI**(uGUI + TextMeshPro, Play가 시작될 때 `InventoryScreen`이 코드로 만든다. 프리팹 없음)
  - 캔버스: Screen Space Overlay, 기준 해상도 1920×1080, 정렬 40. EventSystem이 없으면 `InputSystemUIInputModule`과 함께 만든다.
  - 배낭 창: 왼쪽 위(디버그 패널 자리. 디버그 패널을 함께 켜면 패널이 배낭 오른쪽으로 비킨다. `BackpackScreenRect`), 5열×4행, 제목 "배낭 (n/20)", 아래 줄에 가치 합계와 키 안내.
  - 전리품 창: 오른쪽 위, 큰 제목 "전리품", 머리 줄 "잔해 이름 (n/8)", 닫기 X, 4열×2행, "모두 가져오기" 버튼.
  - 칸: 반투명 둥근 상자, 아이콘, 오른쪽 위 개수, 아래 이름. 호버하면 금색 테두리, 드롭 대상이면 파란 테두리, 거절되면 빨갛게 깜박인다.
  - 조작(`InventoryInteraction`)
    - 드래그 앤 드롭: 옮기기, 합치기, 맞바꾸기. 창 사이로도 된다.
    - Shift+드래그: 절반만 옮긴다.
    - 창의 빈 곳에 놓기: 그 창의 들어갈 자리에 넣는다.
    - 우클릭, 더블클릭, Shift+클릭: 반대편 창으로 보낸다(전리품 ↔ 배낭).
    - 자리가 모자라면 칸이 빨갛게 깜박이고 "배낭이 가득 찼습니다." 같은 메시지가 위에 뜬다.
    - 0.3초 머무르면 툴팁(이름, 설명, 수량/최대, 가치)이 뜬다.
  - 커서 힌트: 잔해 위에서 "클릭 ○○ 잔해 뒤지기" 상자가 커서 옆에 뜬다.
  - 창은 0.12초에 걸쳐 나타나고, 닫을 때는 바로 사라진다(`unscaledDeltaTime`). 닫히면 하던 드래그도 취소된다. 버튼은 키보드 포커스를 갖지 않는다(WASD가 UI 선택을 움직이지 않게).
  - 모양과 크기는 `InventoryStyle`(플레이어의 `InventoryScreen` 인스펙터)에서 바꾼다. 둥근 상자 스프라이트와 대체 아이콘은 `UiKit`이 한 번 만들고 창이 없어질 때 지운다.
  - 글꼴: `Assets/Fonts/NotoSansKR/`(Noto Sans KR Regular·Bold, SIL OFL 1.1, `OFL.txt`)로 만든 Dynamic TMP 폰트 에셋이다. TMP Settings의 기본 폰트로 지정했고, Bold는 굵기 700으로 연결했다. TMP Essentials를 가져왔다(`Assets/TextMesh Pro/`).

## HUD

조작 안내, 위치와 속도, 몬스터(살아 있는 수/전체)·발사·명중·처치, 겨눈 몬스터의 체력, 획득한 아이템(종류별·총 값·땅에 남은 수·자석 반경), 캐릭터의 총(이름·남은 탄/탄창 또는 장전 진행률·연사·무게), 포탑별 총·대상·거리·발사·처치, 발밑 지형(경사·표면·길), 칸 설명과 가장 가까운 점유자, 경로, 상태 줄.

- HUD는 다른 객체가 아는 것을 보여 주기만 한다. 발밑 지형은 `GroundProbe`가 읽는다.
  - `GroundProbe.ForMap(map)`: 맵의 지형과 길로 만든다(지형이 없으면 null). HUD는 플레이어가 선 맵이 바뀔 때만 다시 만든다.
  - `Sample(point)`가 `GroundSample`(`Slope`, `Surface`, `SurfaceWeight`, `Road`)을 돌려준다. 지형 밖은 가장 가까운 가장자리를 읽는다.

## 프리팹과 씬

- `Assets/Characters/Prefab/PlayerCharacter.prefab`에는 `Player`(무기 `Assets/Weapons/Prefabs/K17.prefab`, 자석 3.5 m), `PlayerBody`(중첩된 Character 프리팹), `GameHud`, `PlayerDebugTools`, `GunSights`가 있다. `map_add_play_tester`는 이 프리팹(스폰 포인트가 들일 플레이어)과 Game World 프리팹을 GUID로 찾는다.
- `Assets/Map Resources/Game World.prefab`: `GameWorld`(몬스터 종류 Robot Sphere, 집 배치 이름 `Foremans Cottage`).
  - 자식 `Post Processing`: 게임 전용 전역 Volume(우선순위 10, 프로필 `Assets/Map Resources/Game Post Processing.asset`). Bloom만 담는다(Threshold 0.9, Intensity 3, Scatter 0.7). 맵 분위기 Volume(우선순위 1)보다 높아서 Play에서는 맵 프리셋의 Bloom 대신 이 값이 쓰인다. 톤매핑, 색 보정, 비네트는 그대로 맵 것이다.
  - Threshold는 감마 값이다. 0.9는 선형 약 0.79이고, 빛 받은 땅과 하늘(Hillside 측정 최대 0.44)은 넘지 않는다. HDR emission을 쓰는 것(총알 몸체, 금속 스파크, 아이템·작물 발광)만 번진다.
  - 씬에 Game World 프리팹이 없어 코드로 월드를 만들면(`GameWorld.Create`) 이 Volume도 없다.
- `Assets/Map Resources/Cover Wall.prefab`: 엄폐 벽(`CoverWall`, 박스 콜라이더, `MapNavActor`). Hillside 맵 루트의 `Cover Walls` 아래에 4개가 있다.
- `map_add_play_tester`(`MapPlayTestAuthoring.Place`)는 맵 아래에 `Player Spawn Point`를 놓거나 옮긴다. 프리팹이 비어 있으면 PlayerCharacter 프리팹을 넣는다. 씬에 놓인 플레이어는 지운다(되돌리기 가능). 씬에 Game World가 없으면 Game World 프리팹 인스턴스를 놓는다(`EnsureGameWorld`).
- 모든 맵에 적용할 설정은 프리팹을, 한 맵만 다르게 할 설정은 인스턴스 오버라이드를 고친다.
- Hillside: Game World는 프리팹 인스턴스다. 플레이어는 맵 루트 아래 `Player Spawn Point`(64, 8.85, 107)에서 들어온다. Foremans Cottage 앞마당(집 중심에서 남쪽 6 m)이고, 집 길 쪽(남쪽, yaw 180)을 본다.

## 에디터 툴바

- **Time Scale**(`Editor/TimeScaleToolbar.cs`): 메인 툴바의 재생 버튼 옆에 있는 슬라이더(0~4)와 프리셋 메뉴(×0, ×0.05, ×0.1, ×0.25, ×0.5, ×1, ×2, ×4).
  - Play 중에는 `Time.timeScale`을 바로 바꾼다. 편집 중에는 값만 기억했다가(`SessionState`, 에디터를 끄면 ×1) Play를 시작할 때 적용한다. 그래서 프로젝트 설정(TimeManager)은 바뀌지 않는다.
  - Play를 끝내면 Play 전의 배율로 되돌린다.
  - 게임 틱(`GameWorld`, `Player`)은 `Time.deltaTime`을 쓰므로 함께 느려진다. 카메라 조작과 인벤토리 페이드는 `unscaledDeltaTime`이라 그대로다.
  - Unity는 새 툴바 요소를 숨긴 채 등록한다. 툴바 빈 곳을 우클릭하거나 툴바 메뉴에서 `Planting Day/Time Scale`을 켜고 끈다.

## 늘리기

- **새 관리자**: `GameManager`를 물려받는 클래스를 만들고, `GameWorld.Initialise`의 생성 목록에 한 줄 넣는다. 위치가 틱 순서다. 속성 하나(`public FooManager Foos { get; private set; }`)를 더하면 `world.Foos`로 쓸 수 있다. 다른 관리자는 `Initialize`에서 찾고 이벤트를 구독하며, `Shutdown`에서 끊고 만든 것을 지운다.
- **새 엔티티**: `GameEntity`를 물려받고 `Team`을 정한다. 맞을 수 있으면 `IDamageable`, 겨눌 대상이면 `ITarget`(관리자는 `ITargetSource`), 총을 들면 `IGunHolder`, 처치를 세면 `IKillCredit`을 구현한다. 관리자가 만들거나 등록할 때 `World`를 넣는다.
- **새 데이터**: ScriptableObject(`CreateAssetMenu("Planting Day/…")`)로 만들고, 런타임 기본값용 `CreateDefault()`를 둔다. 필드는 `[SerializeField] private`, 읽기는 프로퍼티다. 테스트나 에디터가 값을 정해야 하면 `internal set`이나 `internal` 메서드(`SetDrops`, `SetKinds`)를 둔다.
- **상태가 있는 것**(총알, 아이템, 효과 같은 것): 자기 `Tick`과 상태 전이를 가진 클래스로 만들고, 관리자는 만들고 풀로 돌리고 센다.
- **월드 간 연결**은 정적 상태가 아니라 이벤트와 계약으로 한다(`GameWorld.Killed`, `Monsters.Killed`, `Projectiles.Hit`, `Items.ItemCollected`, `CollectTargets`).
- 설계 규칙은 저장소 루트의 `CLAUDE.md`(객체지향 설계)를 따른다.

## 테스트

`PWTA.Game.Tests`(Edit Mode). 맵 없이 빈 씬의 평지 월드에서 도는 것이 대부분이다.

- `GameWorldTests`: 관리자 순서와 `Get<T>`, 종료 정리, 같은 팀 통과, 풀이 비었을 때 몬스터 종류의 드롭으로 채운 잔해, 수집기별 자석, 포탑 처치 기록
- `InventoryTests`: 스택부터 채우기·남는 수, 옮기기·합치기·맞바꾸기, 절반 옮기기와 맞바꾸기 거절, QuickMove·TakeAll의 부분 이동, 바뀔 때만 한 번 알림, 전리품 굴림(가중치·한도·칸 수)
- `ImpactTests`: 효과표의 우선순위(표 항목 → 재질 기본 → 표 기본), 표가 없으면 재질 기본, 튕긴 맞음의 크기와 `Facing`, 마커가 물리 재질보다 앞서고 없으면 카탈로그 기본, 메모리 지형에서 강한 레이어와 땅 위 높은 점(나무), 실제 탄으로 땅·벽(재질 효과, 탄의 항목이 있으면 그것), 도탄은 `Glancing`, 몬스터는 탄의 표에서 자기 재질로 한 번(탄은 더하지 않음)·발차기는 재질 기본, 플레이어는 몸 재질, 효과표 없는 탄은 `sparkColor`, 월드의 `ImpactView`가 `HitBurst`·`Spark`로 그림, 다섯 효과 프리팹이 한 번만 터짐, 금속 불꽃이 Stretched Billboard·World·중력 0·원뿔이 법선 방향·끝에 크기 0·트레일/충돌/라이트 없음·팩 원본이 아닌 자기 머티리얼, 금속 먼지가 스파크와 같은 점·축에서 같은 순간 나오고 더 느리고 오래 가며 감속(Limit+Drag)·끝에 투명·스파크 뒤에 그려짐, 누가 무슨 재질인지(몬스터, 플레이어, Cover Wall, 탄의 표), 카탈로그가 Hillside 지형의 레이어를 모두 앎
- `PlayerSilhouetteTests`: `Layers.Set`이 꺼진 자식까지 덮음, 플레이어 프리팹의 렌더러가 모두 `Player` 레이어, 셰이더가 Mask·Silhouette 두 패스, PC·Mobile 렌더러에 마스크 → 실루엣 순서로 `Player` 레이어만 그리는 기능
- `LootTests`: 처치하면 풀의 아이템을 든 잔해가 남음(움직이지 않고 대상 아님), 다 꺼내면 사라지고 몸이 되살림 대기, 수명, 최대 잔해 수, 되살리면 잔해 끝, 땅 거리로 가장 가까운 잔해
- `GroundProbeTests`: 메모리에 만든 지형에서 경사, 가장 강한 레이어와 비중, 지형 밖, 지형 없는 맵
- `PlayerPartsTests`: 조준(적대 대상 잠금, 땅 0.5 m, 허공, 커서 없음), `CollectTargets`(살아 있고 활성인 적대 대상만), 처치 알림(`IKillCredit`), `RouteFollower`(벽 돌아가기, 막힌 칸 대체, 닿을 수 없는 곳 거절. 평지 테스트 맵), 플레이어 프리팹의 무기(K17.prefab, 스펙, 꺼진 섬광, 캐릭터에 총 없음), 무기 섬광 시간
- `HeldGunTests`: 왼손 목표 = 오른손 목표 + 무기 왼손 그립(오른손 목표는 그대로), Rifle·K17 각각 틀을 돌려도 원점이 오른손에·왼손 그립이 왼손 목표에 붙고 총열이 조준을 따름, 두 무기가 원점 규칙을 지킴(총구 +Z 앞·손 축 위, 왼손이 앞, 개머리판이 뒤, 손잡이가 원점 아래, 꺼진 섬광), `PlayerWeapon`이 프리팹 스펙으로 총을 만듦(없으면 기본 총, 교체하면 새 총)
- `PlayerMovementTests`: `ScriptedStride`(의도한 속도 × dt, 높이 버림, 정지 시 이동 없음), `PlayerMovement`(벽 앞에서 멈춤, 경로 중에는 옆으로 가는 이동량도 경로선을 따라 도착), `RootMotionAim`(거리는 루트 모션, 방향은 의도, 서 있을 때는 클립 그대로). `RootMotionStride`는 Animator가 있어야 해서 Play 모드에서 확인한다.
- `CoverTests`: 벽 외곽의 가장 가까운 면(회전, 모서리, 안쪽), 엄폐 들어가기·벽을 향한 방향과 왼쪽 걷기의 45° 회전·벽 따라 걷기·내적 0.42/0.57 경계·구르기와 경로에서 풀림, 장전 중 Actions 가중치, 장전 중에는 사격 자세를 다시 걸지 않음, 방아쇠로 일어서기·0.2초 뒤 사격 가능·0.6초 뒤 다시 앉기, 일어서는 동안의 양손 자세 가중치, 월드의 가장 가까운 벽 찾기(중복 없음, 파괴된 벽 빠짐, 종료 시 비움)
- `AimSwayTests`: 서 있으면 떠돌지 않음, 걷기가 달리기보다 훨씬 안정, 엄폐 중 감소, 반동이 사격선 좌우(양쪽 모두)로 튀고 1초 뒤 5% 미만, 내려다보는 카메라에서 반동이 탄의 수평 각도를 1° 넘게 바꿈(화면 위쪽 반동은 0.01° 미만), 엄폐 중 반동 감소, 오프셋이 폭 + 반동을 넘지 않고 시드가 같으면 같음, 화면 크기 비례, 기본 `aimKick`, 크로스헤어 틱 배치
- `GunTests`(탄창: 빈 탄창 자동 장전·장전 중 사격 불가·수동 장전 조건·탄창 없는 총, 퍼짐: 0이면 그대로·원뿔 안·가장자리까지·사방으로·수직 조준, 에셋별 퍼짐 값), `ItemTests`(던진 아이템, 처치는 바닥에 뿌리지 않음, 자석이 배낭에 넣음, 가득 찬 배낭이면 바닥에 남음), `TurretTests`
- `BulletTests`: 한 발마다 프리팹 복사본이 날아감(+Z가 비행 방향, 착탄하면 몸체가 숨고 트레일이 사라지면 풀로), 프리팹별 풀 재사용, 프리팹이 없으면 기본 총알, 총·포탑·무기 프리팹이 고른 총알을 쏨, 무기·로봇 프리팹과 총알 프리팹 에셋 연결
- `SpawnPointTests`: `SpawnSchedule`(시작 수가 최대·한도로 잘림, 간격마다 한 마리, 꽉 차거나 비활성이면 시계 멈춤, 자리를 못 찾으면 다시, 총 한도), `SpawnArea`(회전된 사각형 안의 점, 모서리), `SpawnKind.Pick`(가중치 경계, 빈 항목·가중치 0), 평지 월드에서 시작 수만큼 영역 안에 스폰·`Spawner` 설정, 죽은 몬스터를 월드가 아니라 포인트가 간격 뒤 같은 몸으로 되살림(잔해가 사라진 뒤)·최대 수, 잔해가 서 있으면 그 몸 대신 새 몸, 활성 반경, 파괴되면 빠짐·월드는 스스로 몬스터를 내지 않음
- `MonsterTests`: 평지 테스트 맵(`MapTestMaps.WithFlatMap`)에서 배회, 피격, 죽은 뒤 잔해로 남고 잔해를 치우면 꺼짐, `Respawn` 뒤 그리드 표식 복구. 이 맵을 만드는 테스트는 에디터 GPU 오류를 낸 적이 있어, 씬을 저장한 뒤 돌린다.
