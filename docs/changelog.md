# 변경 이력

새 항목이 위에 옵니다. 현재 동작은 [map-tool-spec.md](map-tool-spec.md)에 정리되어 있고, 이 문서는 바뀐 내용과 당시의 측정·검증 기록을 남깁니다.

## 2026-12-08 절차적 잔디: 위에서 볼 때 눕히기

- 탑뷰에서 잔디가 어색했다. 서 있는 잎은 길이가 거의 보이지 않아 어두운 가시처럼 보였고, 포기 사이로 흙이 보였다. 카메라가 내려다볼수록 잎을 포기 바깥쪽으로 더 눕히게 했다. 자세한 동작은 map-tool-spec.md "절차적 잔디 › 위에서 볼 때 눕히기".
  - 셰이더 `Planting Day/Procedural Grass`: 머티리얼 값 Lean Seen From Above(0.9 rad), From Pitch(35°), Full At Pitch(75°). `GrassDeform`의 굽힘 벡터에 더한다.
  - `GrassView`(새 파일): 카메라 피치의 sin을 `_GrassViewDown`으로 올린다. `FoliageEffects`가 카메라마다 렌더링 직전에 부른다.
- 비교(Hillside 스폰 근처, 거리 7 m, 피치 24/55/70/85°, 눕힘 0 / 0.6 / 0.9): 70°와 85°에서 잎이 펼쳐지며 길이와 초록색이 드러나고 땅을 덮는 면적이 커졌다. 0.9가 가장 꽉 차 보였고 납작하게 깔리지는 않았다. 24°는 바뀌지 않는다.
- 남은 것: 포기 사이 흙 색(지면색 맞추기)과 별 모양 반복(클럼프 다양화)은 그대로다.
- 테스트: 피치 → 값(0°·30°·90°·−20°), 카메라마다 자기 피치로 렌더링, 셰이더 기본값(35° 미만은 그대로).

## 2026-12-08 게임 Bloom

- `Game World.prefab`에 자식 `Post Processing`(전역 Volume, 우선순위 10)과 프로필 `Assets/Map Resources/Game Post Processing.asset`을 더했다. Bloom만 담는다.
  - 전 → 후(Hillside, Play): 맵 프리셋 overcast의 Bloom Threshold 1.1·Intensity 0.1·Scatter 0.65 → 게임 Bloom 0.9·3·0.7. 다른 맵 프리셋(0.1~0.6)도 Play에서는 이 값으로 덮인다. 맵 에셋과 MapAtmosphere 프리셋은 고치지 않았다.
  - 측정: 게임 시점 HDR 버퍼에서 하늘 최대 0.44, 선형 0.5를 넘는 화소는 23만 개 중 160개(총알, 스파크, 발광체)뿐이었다. 그래서 Threshold를 감마 0.9(선형 0.79)로 두면 장면은 번지지 않고 발광체만 번진다. 0.5(선형 0.21)는 장면 전체가 흐려진다.
  - 스파크는 가늘어서 Intensity 0.8~1.5에서는 차이가 거의 보이지 않았다. 3에서 따뜻한 번짐이 보이고, 로봇 몸체와 집, 하늘은 그대로였다.
  - 스파크 머티리얼 발광을 −2, −1 EV로 올려 보기도 했지만 번짐보다 색이 하얗게 날아가서 −3 EV 그대로 뒀다.
- 테스트: Game World 프리팹에 전역 Volume이 하나 있고, 맵보다 우선순위가 높고, 프로필에 Bloom만 있으며, Threshold가 0.85 이상이다.

## 2026-12-08 에디터 툴바 Time Scale

- 메인 툴바 재생 버튼 옆에 Time Scale 슬라이더(0~4)와 프리셋 메뉴를 더했다(`Game/Editor/TimeScaleToolbar.cs`, Unity 6 `MainToolbarElement`). 자세한 동작은 game-framework.md "에디터 툴바".
  - Play 중에는 바로 적용, 편집 중에는 기억했다가 Play 시작 때 적용, Play가 끝나면 Play 전 배율로 되돌린다. 프로젝트 설정(TimeManager.asset)은 바뀌지 않는다.
  - 확인: 편집 중 ×0.25 선택 → `Time.timeScale` 1 그대로, Play 시작 → 0.25, Play 중 ×2 → 2, Play 종료 → 1. `ProjectSettings` 변경 없음.
  - 새 툴바 요소는 Unity가 숨긴 채 등록해서, 이 에디터에서는 한 번 켜 두었다.

## 2026-12-07 금속 피격 먼지 전용 머티리얼

- 게임 시점에서 금속 먼지가 0.4초 뒤 거의 보이지 않아 `Impact Metal`의 `Dust`에 전용 머티리얼 `Impacts/Effects/Materials/Impact Metal Dust.mat`을 줬다. 팩의 `DustPuffParticle.mat` 복사본이고, 원본은 흙·돌·나무 효과와 팩 데모가 그대로 쓴다.
  - 발광 0.32 회색 → (0.6, 0.56, 0.51), 그림자 받기 켬 → 끔, 소프트 파티클 1 m → 0.3 m. 셰이더(Particles/Lit), 알파 블렌드, 텍스처는 그대로.
- 측정해 보니 밝기(발광 0.32/0.6/0.9)보다 알파가 문제였다. 시트의 뒤 프레임이 거의 투명해서, 수명에 고르게 넘기면 0.4초쯤 이미 옅은 프레임이다. 시트 구성(2×2, Grid)은 그대로 두고, 프레임 곡선만 수명 70%까지 앞의 두 프레임에 머물게 했다(0 → 0.45 → 1).
- 결과: 게임 시점에서 0.4초에 먼지 덩어리가 보이고, 0.6초에도 옅게 남는다.
- 테스트: 금속 먼지가 팩 원본이 아닌 자기 머티리얼을 쓰고, 수명 절반에 앞 프레임이다.

## 2026-12-07 금속 피격 먼지 개선

- `Impact Metal.prefab`의 `Dust`를 제자리에서 부푸는 연기에서, 스파크와 같은 축으로 분출했다가 빠르게 감속하며 퍼지는 먼지로 바꿨다. 값은 game-framework.md "피격 효과 › 에셋".
  - 전 → 후
    - 방출: 모양 꺼짐(한 점), 속도 3, 30개 → 원뿔 32°·반지름 0.05, 속도 4~9, 8~15개. 위치는 스파크와 같게(0.02 m 앞)
    - 수명 0.1~0.5초 → 0.5~0.9초. 크기 1(×2까지 커짐) → 0.4~0.8(×0.3 → 1.8), 회전 0 → 0~360°
    - 시뮬레이션 Local → World, 중력 0.1 → −0.05~0, 재생 시간 2 → 1초
    - Limit Velocity 3(Dampen 1) → 9에서 빠르게 떨어지는 곡선(Dampen 0.4) + Drag 2
    - 알파: 시작 0.26, 끝까지 유지 → 시작 1, 수명 50%까지 유지, 끝에서 0
    - Noise 없음 → 0.3(초반 0에서 커짐), Sorting Fudge 0 → 5(스파크가 위에 보인다)
  - 측정: 0.05초에 스파크 1.1 m·먼지 0.4 m, 0.2초에 스파크 3.8 m·먼지 1.3 m(속도 9 → 4.5), 0.4초에 먼지 1.7 m(속도 0.9).
- 머티리얼과 텍스처 시트는 그대로다. 시트의 먼지가 칸의 약 40%만 차지하고 뒤 프레임이 옅어서, 크기와 알파는 요청 기준보다 키웠다.
- 검증: Hillside Play에서 포탑 피격을 게임 카메라 거리(11.6 m)와 옆에서 찍었다.
  - 옆에서는 분출 → 감속 → 팽창 → 회색으로 옅어짐이 보인다.
  - 게임 시점에서는 0.2~0.4초에 갈색 먼지가 옅게 보이고 0.6초쯤 거의 사라진다. 흐린 날 조명에서 Lit 머티리얼의 회색이 어두운 땅과 대비가 낮기 때문이다. 공유 머티리얼의 소프트 파티클 거리(1 m)를 임시로 0.25 m로 줄여 봐도 차이가 작아 머티리얼은 고치지 않았다.
- 테스트: `MetalDustBurstsWithTheSparksButSlowerLongerAndBehindThem`. 170개 통과.

## 2026-12-07 금속 피격 불꽃 개선

- `Impact Metal.prefab`의 `Sparks`를 굵은 트레일에서 가늘고 길게 직선으로 뻗는 Stretched Billboard 불꽃으로 바꿨다. 값은 game-framework.md "피격 효과 › 에셋".
  - 전 → 후
    - 그리기: 트레일(폭 0.5~0.1, 렌더러 머티리얼은 엉뚱한 소나무 billboards.mat이었으나 모드 None이라 안 쓰임) → Stretched Billboard(Speed Scale 0.025, Length Scale 3, Camera Scale 0, 최소 화면 크기 0.006)
    - 수명 0.15~0.35초 → 0.15~0.3초, 속도 8~15 → 10~18, 크기 0.3 → 0.1~0.16, 원뿔 5° → 25°(반지름 0.02), 버스트 15~20 → 15~25
    - Size over Lifetime 0 → 2배로 커짐 → 45%까지 1, 끝에서 0. Color over Lifetime 끔 → 흰 노랑 → 주황 → 어두운 주황, 끝에서 투명
    - 위치: 루트 앞 0.38 m → 0.02 m(맞은 점에서 나온다)
  - 0.22초에 약 4.3 m, 0.15초에 약 2.8 m까지 뻗는다(전에는 트레일이 0.2~0.3초).
- 머티리얼: 팩의 `MetalSparks.mat`은 팩 데모 MetalImpacts도 쓰므로 고치지 않고 `Impacts/Effects/Materials/Impact Metal Sparks.mat`으로 복사해 고쳤다. Base (2, 1.25, 0.07) → #FFF2D0, Emission (95.9, 57.2, 22.1) → #FFB45C × −3 EV.
  - 요청 기준(+2~3 EV)은 측정해 보니 흰색으로 날아갔다. 이 셰이더는 버텍스 색을 선형 변환 없이 쓰고 발광을 버텍스 색과 상관없이 더하며, 게임은 ACES 톤매핑이다. −3 EV에서 초반은 흰 노랑, 후반은 주황으로 보인다.
  - 런타임에 이 머티리얼을 덮어쓰는 코드(MaterialPropertyBlock 등)는 없다.
- `Impact.Facing`: 맞은 방향의 반대 → 맞은 면의 법선(없으면 맞은 방향의 반대, 그다음 위). 모든 재질 효과가 표면에서 바깥으로 뿜는다.
- 직접 다시 넣은 `Dust`, `Decal`은 반복과 playOnAwake를 끄고 Hierarchy 크기로 바꿨다. 반복이 켜져 있으면 풀이 인스턴스를 돌려받지 못하고, 옛 자리에서 2초마다 다시 터진다.
- 프리팹 루트 스케일 10 → 1. 풀이 인스턴스의 스케일을 덮어써서 게임에서는 원래 쓰이지 않던 값이다.
- 순간 섬광은 더하지 않았다. 게임 카메라(11.6 m)와 그 두 배 거리에서 스파크만으로 맞은 자리가 보인다.
- 테스트: `MetalSparksAreThinStreaksOutOfTheSurface`. "Decal 없음" 검사는 뺐다. 169개 통과.

## 2026-12-07 피격 효과: 탄 종류 × 맞은 재질

- 맞은 자리의 모습을 탄 종류와 맞은 재질(흙, 돌, 나무, 금속, 살)로 정하게 했다. 자세한 구조는 game-framework.md "피격 효과".
  - 새 개념(`Runtime/Impacts/`)
    - 재질 `SurfaceDefinition`
    - 효과 `ImpactEffect`(`ParticleImpact`, `FlashImpact`, `ImpactEffectList`)
    - 탄의 재질별 효과표 `ImpactSet`
    - 땅과 배치물의 재질을 알려 주는 `ISurfaceProbe`/`WorldSurfaces`(규칙: 마커 → 물리 재질 → 길 → 지형 레이어·지형 나무 → 기본)와 `SurfaceCatalog`, `SurfaceMarker`
  - 대상에 맞으면: 탄이 `DamageInfo.Impacts`(자기 효과표)와 `Normal`을 넘기고, 대상이 자기 재질로 고른다. `Monster`는 정의의 `surface`, 플레이어 히트박스는 `Player.bodySurface`.
  - 그 밖의 것에 맞으면: 탄이 스스로 재질을 판단해 자기 효과표의 효과를 낸다. 도탄은 `Glancing`이다.
  - 바뀐 API
    - `MonsterDefinition.hitEffect`(파티클)는 `surface`(재질)로 바뀌었다.
    - `IDamageable.ShowsOwnHits`와 `Ricocheted`의 `flash` 인자를 없앴다. 대상은 언제나 자기 피격을 직접 보여 준다.
    - `ProjectileManager`는 불꽃을 그리지 않는다.
    - `ProjectileDefinition`에 `impacts`가 생겼다. 비면 총알 프리팹의 `sparkColor` 구 불꽃으로, 전과 같다.
    - `GroundProbe.DominantLayer`를 떼어냈다.
    - `EffectManager.HitBurst`에 크기 인자가 생겼고, `EffectManager.Impacts`(`IImpactView`)가 새로 생겼다.
    - `EffectSettings.surfaces`가 생겼다.
- 에셋(`Assets/Map Resources/Impacts/`)
  - 재질 다섯 개와 효과 프리팹 다섯 개: ParticlePack Sand, Stone, Wood, Flesh, Metal Impacts의 HitEffect를 한 번만 터지게 만들었다. 팩 원본은 그대로다.
  - `Monster Hit Metal.prefab`은 `Impacts/Effects/Impact Metal.prefab`으로 옮겼다(GUID 그대로).
  - Surface Catalog: 모든 지형 레이어, 물리 재질 Rock, Gravel, Wood, 지형 나무.
  - 탄 효과표: Rifle Rounds, Heavy Rounds. 포탑 탄은 금속에 맞으면 불꽃이 더해진다.
  - 연결
    - Rifle Bullet, Heavy Bullet → 효과표
    - 로봇 → Metal, 플레이어 → Flesh
    - Game World → 카탈로그
  - 마커: Cover Wall(돌), Foremans Cottage(나무), 콜라이더가 있는 소나무 프리팹 17개(나무), Hillside의 House Turret(금속, 씬 저장). 소나무 프리팹은 다시 저장하면서 Unity 직렬화 형식 갱신 줄이 함께 바뀌었다.
- `Impact Metal`(전 Monster Hit Metal)에는 사용자가 지운 `Dust` 대신 빈 서브 이미터 칸이 남아 있었다. 빈 칸만 지우고 `Sparks`는 그대로 두었다.
- 확인
  - `PWTA.Game.Tests` 168개 통과. 새 `ImpactTests` 13개가 `MonsterHitEffectTests`를 대신한다.
  - Hillside Play
    - 재질 판별 결과
      - 풀밭 지형: Soil
      - 길: Stone
      - Cover Wall: Stone
      - 오두막 벽: Wood
      - 포탑 받침: Metal
      - 로봇: Metal
    - 각 효과를 맞은 점에서 재생해 옆에서 찍었다.
      - 벽에서는 돌 조각, 오두막에서는 나무 조각, 포탑과 로봇에서는 불꽃이 쏜 쪽으로 튀었다.
      - 흙 먼지는 위에서 찍은 화면에서 잘 구분되지 않았다.
    - 콘솔 오류 없음.

## 2026-12-07 몬스터 피격 시 구 모양 불꽃 제거

- 자기 피격 이펙트가 있는 몬스터(Robot Sphere, Test Shape)를 맞힌 탄은 구 모양 불꽃을 그리지 않는다. 그 몬스터에서 튕긴 도탄도 마찬가지다.
  - `IDamageable.ShowsOwnHits`(기본 구현 false)를 더했다. `Monster`는 정의에 `hitEffect`가 있으면 true다. `ProjectileManager.Damaged`와 `Bullet.TryRicochet`→`Ricocheted(…, flash)`가 이를 보고 불꽃을 건너뛴다.
  - 땅·벽에 맞거나 튕긴 탄, 플레이어 히트박스에 맞은 탄의 불꽃은 그대로다.
- 확인: `PWTA.Game.Tests` 160개 통과. 새 테스트 `ARoundAddsNoFlashOnAMonsterThatShowsItsOwnHit`: 실제 탄으로 이펙트 있는 몬스터를 맞히면 불꽃 0개·피격 이펙트 1번, 이펙트 없는 몬스터는 불꽃 1개.

## 2026-12-07 몬스터 피격 이펙트 (MetalImpacts HitEffect)

- 몬스터가 총알이나 발차기에 맞으면 맞은 점에서 금속 피격 이펙트(먼지와 불꽃)가 쏜 쪽으로 튄다.
  - `MonsterDefinition.hitEffect`(새 "Hit" 항목)에 파티클 프리팹을 둔다. Robot Sphere와 Test Shape에 `Monster Hit Metal`을 연결했다.
  - `Monster.TakeDamage`가 살아 있을 때 `EffectManager.HitBurst`로 재생한다. 인스턴스는 `ParticleBursts`가 프리팹별 풀로 다시 쓴다(동시 최대 24개).
  - `Monster Hit Metal.prefab`은 ParticlePack `MetalImpacts`의 `HitEffect`를 복사해 만들었다(원본 그대로). 반복을 끄고, 루트가 서브 이미터를 깨우는 파티클 1개만 내게 했다. 루트의 0.75 m 반구 방출 모양을 꺼서 맞은 점에서 터지게 했고, 총알 자국 `Decal`은 뺐다.
- PC 렌더러에서 꺼 두신 실루엣 기능 두 개는 그대로 두었다. 실루엣 테스트는 기능이 켜져 있는지는 보지 않고 설정만 확인하도록 바꿨다.
- 확인
  - `PWTA.Game.Tests` 159개 통과. 새 `MonsterHitEffectTests` 4개.
  - Hillside Play
    - 다른 몬스터와 떨어진 로봇을 옆에서 찍으니, 공 왼쪽에 맞은 탄에서 먼지가 맞은 점에 피고 불꽃이 쏜 쪽(왼쪽)으로 날아갔다(시뮬레이션 0.03초, 0.1초 시점).
    - 포탑 연사 중 피격 이펙트 70회에 인스턴스는 6개로 유지됐다.
    - 콘솔 오류 없음.

## 2026-12-07 가려진 플레이어 실루엣

- 플레이어가 지붕·벽·나무 뒤에 가려지면 가려진 부분이 하늘색 실루엣(가장자리가 진함)으로 보인다.
  - URP Render Objects 기능 두 개(`Player Silhouette Mask`, `Player Silhouette`)를 PC·Mobile 렌더러에 더했다. 새 `Player` 레이어(6번)만 그린다.
  - 셰이더 `Planting Day/Player Silhouette`: 마스크 패스가 보이는 픽셀에 스텐실을 표시해 자기 팔·총에 가린 몸은 제외하고, 실루엣 패스는 0.4 m 넘게 앞에 있는 물체에 가린 곳만 칠한다(발치의 풀 제외).
  - `PlayerCharacter.prefab`을 `Player` 레이어로 옮겼다. 모델·배낭·든 총은 Play 중에 만들어질 때 몸의 레이어를 물려받는다(`Layers.Set`). 프리팹을 다시 저장하면서 코드에만 있던 발차기 설정 기본값이 프리팹에 함께 기록됐다(값은 같음).
  - 테스트 어셈블리에 URP 런타임 참조를 더했다.
- Play를 끝낼 때 열려 있던 전리품 창이 이미 사라진 드래그 아이콘을 숨기려다 나던 `MissingReferenceException`을 고쳤다(`DragGhost.Hide`).
- 확인
  - `PWTA.Game.Tests` 155개 통과. 새 `PlayerSilhouetteTests` 5개.
  - Hillside Play
    - 스폰 지점에서 집 지붕 뒤에 가린 플레이어가 몸·배낭·총까지 실루엣으로 보였다.
    - 몸의 절반만 가린 상자 뒤에서는 가린 쪽만 실루엣이고 보이는 쪽은 평소대로였다.
    - 풀밭에 서 있을 때 다리에 실루엣이 생기지 않았다.
    - 콘솔 오류 없음.

## 2026-12-07 사격 반동 카메라 떨림

- 흔들림 각도를 최대 1°로 제한했다(이전 기본 회전 2.5°, 기울기 1.5°). 상하·좌우 회전은 둘을 합친 크기로 제한해 대각선에서도 1°를 넘지 않고, 기울기도 1° 이하다. 테스트 `AFullShakeNeverTurnsTheViewMoreThanADegree`를 더했다.

- 사격하면 플레이어 카메라가 흔들린다. 플레이어 자기 총, 포탑, 로봇 등 모든 총의 발사가 대상이고, 총구가 플레이어에게서 멀수록 약해진다.
  - 총 정의마다 `recoilShake`(`RecoilShakeSettings`: trauma, range, kick)를 둔다. 소총은 0.22, 6 m, 0.05 m이고 블래스터는 0.3, 8 m, 0.06 m다. 포탑은 가장 강한 무기라 0.4, 16 m, 0.12 m다.
  - 흔들림은 trauma 방식(`CameraShake`)이다. 발마다 더해지고 스스로 줄어들며, `trauma^1.5`만큼 노이즈로 시점의 각도·기울기·위치를 흔든다. 사격 반대 방향으로 밀렸다가 돌아온다. 한계는 `GameCamera.shakeTuning`에 있다.
  - 연결: `ProjectileManager.GunFired` 이벤트 → 플레이어의 `RecoilShakeListener` → `ICameraShake`(GameCamera).
- 에디터에서 바꾼 디스토션 값(포탑 세기 0.5·반지름 2 m, 소총 세기 1·반지름 0.3 m, 블래스터 꺼짐)은 그대로 두었다. 정해진 값을 확인하던 디스토션 에셋 테스트는 소총과 포탑이 켜져 있고 포탑이 가장 넓은지만 보도록 바꿨다.
- 확인
  - `PWTA.Game.Tests` 149개 통과. 새 `RecoilShakeTests` 5개: 한계 안에서 흔들리고 사라짐, 약한 흔들림과 강한 흔들림의 차이, 거리 감쇠·밀림 방향·꺼진 총·구독 해제, GameCamera가 흔들렸다가 제자리로 돌아옴, 포탑이 가장 강하고 멀리까지 느껴짐.
  - Hillside Play
    - 스폰(포탑 총구에서 9.8 m)에서 포탑 연사 중 trauma가 0.1 이하로, 거의 느껴지지 않았다.
    - 자기 소총 한 발에 0.04에서 0.18로 오르고, 사격 반대쪽으로 2 cm 밀렸다.
    - 포탑에서 4.8 m까지 걸어가니 0.7~0.97로 쌓여 시점이 최대 1.4°까지 흔들렸다.
    - 콘솔 오류 없음.

## 2026-12-07 총구 디스토션을 폭발 모양으로

- 둥근 링이 너무 정형적이어서 귀엽게 보였다. 폭발하듯 빠르게 나타났다 사라지는, 찢어진 모양으로 바꿨다.
  - 모양: 둘레를 따라 반지름·두께가 흔들리고, 노이즈로 일렁이고, 덩어리 사이가 끊긴다. 안쪽 아지랑이가 차 있고, 밀리는 방향도 흐트러진다. 사격 방향으로 더 길게 뻗는다. 발마다 무작위 값으로 모양이 다르다.
  - 시간: 처음부터 크기 35%·세기 50%로 튀어나오고, 수명의 12% 안에 최대가 된 뒤 제곱으로 빠르게 사라진다.
  - 새 설정 `MuzzleDistortionSettings.ragged`(0 둥근 링 … 1 가장 찢어짐).
  - 셰이더에 `_Ragged`, `_Seed`, `_Direction`(효과마다), `_Stretch`, `_Body`(머티리얼)를 더했다.
- 총 값을 바꿨다(사용자 요청: 포탑 반지름 3 m, 나머지 0.5 m).

  | 총 | 세기 | 반지름 | 수명 | 찢어짐 |
  | --- | --- | --- | --- | --- |
  | 소총 | 0.1 m | 0.5 m | 0.11초 | 0.75 |
  | 포탑 | 0.06 m | 3 m | 0.07초 | 0.7 |
  | 블래스터 | 0.16 m | 0.5 m | 0.16초 | 0.85 |

- 확인
  - `PWTA.Game.Tests` 144개 통과. 타이밍 테스트를 새 동작(시작 크기·세기, 12% 안에 최대, 절반 시점에 크기 90% 이상·세기 35% 미만, 수명 끝)에 맞게 바꿨다. 에셋 테스트는 새 반지름을 확인한다.
  - Hillside Play: 옆 카메라로 과장된 세기(0.3 m)의 효과 3개를 나란히 멈춰 찍었다. 각각 다르게 찢어진 비대칭 모양이고 앞쪽으로 부풀었다. 실제 포탑의 3 m 효과도 멈춰 찍었는데, 포탑 머리 둘레로 불규칙한 구름 모양이 사격 방향으로 치우쳐 퍼졌다.

## 2026-12-07 총구 디스토션 충격파

- 모든 총이 쏠 때마다 총구 앞에서 굴절 링이 퍼진다(화면 디스토션). 링 뒤의 화면이 바깥으로 밀려 공기가 밀려나는 것처럼 보인다.
  - 총 정의마다 `fireDistortion`(`MuzzleDistortionSettings`: 세기, 반지름, 시간, 두께, 앞 거리)을 둔다.
  - 포탑(Turret MG)은 연사가 빨라 작고 짧게, 로봇 블래스터는 크고 길게, 소총(K17 포함)은 그 중간으로 넣었다.
  - 모든 발사가 지나는 `ProjectileManager.Fire(gun, …)`에서 `EffectManager.MuzzleShock`을 부른다. 효과는 `IEffect`(`MuzzleDistortion`)이고 쿼드를 풀에서 다시 쓴다.
- 새 셰이더 `Planting Day/Muzzle Distortion`. URP Opaque Texture를 밀어 다시 그리고, 깊이 텍스처로 앞에 있는 물체가 링 안으로 끌려 들어오지 않게 한다.
  - 머티리얼은 `Assets/Map Resources/Effects/Muzzle Distortion.mat`이고 Game World의 `effectSettings.muzzleDistortion`에 연결했다(빌드에 셰이더가 들어가도록 에셋으로 참조).
  - PC 파이프라인(`PC_RPAsset`)의 Opaque Downsampling을 2배 축소에서 None으로 바꿨다. 축소하면 링 부분이 흐려진다. Opaque Texture를 쓰는 곳은 이 효과뿐이다.
  - Mobile 파이프라인은 Opaque Texture가 꺼져 있어 효과를 그리지 않는다.
- 확인
  - Edit Mode `PWTA.Game.Tests` 144개 통과. 새 `MuzzleDistortionTests` 4개: 발사마다 하나·세기 0이면 없음, 링이 처음에 빠르게 퍼지고 시간에 맞춰 끝남·풀로 돌아감, 총 에셋 값의 크기 순서, Game World 프리팹의 머티리얼과 셰이더.
  - Hillside Play
    - 시간을 멈추고 링을 켠 화면과 끈 화면을 비교했다. 실제 소총 한 발 0.06초 뒤에 집 벽 모서리와 잔디가 링을 따라 휘었고, 링 앞의 총과 팔은 그대로였다.
    - 처음 버전은 링 뒤쪽에서 앞에 있는 지붕 모서리를 끌어와 휘게 그렸다. 깊이 확인을 넣어 고쳤다.
    - 발사 637발(대부분 집 포탑) 동안 링 오브젝트는 5개만 만들어졌다.
    - 콘솔 오류 없음.

## 2026-12-07 디버그 HUD 숨김, 배낭 창 위치, 인벤토리 중 조준 끔

- 디버그 HUD(`GameHud`)는 처음에 숨겨져 있고 `~`(백쿼트) 키로 보이고 숨긴다. 예전 키는 H였다. 플레이어 프리팹의 `showHud`를 끔으로 바꿨다.
- 배낭 창을 디버그 HUD가 있던 왼쪽 위로 옮겼다. 둘을 함께 켜면 디버그 HUD가 배낭 오른쪽에 그려진다.
- 인벤토리 창이 열린 동안은 조준과 사격이 꺼진다.
  - 조준 광선과 크로스헤어가 없어지고 시스템 커서가 보인다. 몸은 이동 방향을 본다.
  - 카메라는 커서 쪽 앞보기를 그 자리에 둔다(`GameCamera.HoldLook`).
  - 이동과 구르기는 그대로다.
- Esc는 한 번에 배낭과 전리품 창을 모두 닫는다. 킥 중에도 닫고, 창은 페이드 없이 바로 사라진다. 창이 열려 있던 Esc는 경로를 취소하지 않는다. 배낭 키 안내는 "Tab·Esc 닫기"로 바꿨다.
- 확인
  - `PWTA.Game.Tests` 140개 통과.
  - Hillside Play에서 `Player.Step`에 명령을 직접 넣어 확인했다.
    - 배낭을 연 채 방아쇠를 20프레임 당겼다. 발사 0발, 조준 없음.
    - Esc 한 번으로 배낭이 닫혔고, 다음 화면 갱신에서 창이 바로 사라졌다. 같은 방아쇠로 다시 쏘았다.
    - 잔해를 연 상태에서도 Esc 한 번에 두 창이 닫혔다.
    - `~`로 디버그 HUD를 켜면 배낭 오른쪽에 그려지는 것을 화면으로 확인했다.
    - 콘솔 오류 없음.

## 2026-12-07 인벤토리 UI와 몬스터 잔해 파밍

- 몬스터가 죽으면 폭발해 아이템을 뿌리고 사라지던 것을 바꿨다. 이제 그 자리에 부서진 모습의 **잔해**(`MonsterWreck`)로 남는다. 조각 4개와 작은 불꽃이 나고, 잔디 충격파는 그대로다.
  - 잔해에는 Game World `lootSettings.pool`(새 아이템 10종)에서 무작위로 2~6스택(스택당 1~5개)이 들어 있다.
  - 다 꺼내면 먼지 불꽃과 함께 사라진다. 그 뒤에야 스폰 포인트가 그 몸을 다시 쓴다.
  - 비우지 않은 잔해는 180초 뒤 사라진다. 동시에 서 있는 잔해가 20개를 넘으면 가장 오래된 것부터 사라진다. Hillside Play에서 집 포탑이 로봇을 계속 처치해, 약 2분 만에 잔해가 41개 쌓였기 때문이다.
  - 로봇은 애니메이터를 멈추고 기울어 가라앉으며 어두운 머티리얼로 바뀐다. 프리미티브 몬스터는 쓰러지고 검게 탄다. `MonsterBehavior`에 추상 메서드 `ShowWreck()`을 더했다.
- 인벤토리(uGUI + TextMeshPro, 코드로 생성)
  - 왼쪽 아래는 배낭 20칸, 오른쪽 위는 전리품 8칸이다.
  - 잔해를 좌클릭하면 연다. 멀면 걸어가서 연다. 커서가 잔해 위에 있으면 총을 쏘지 않는다.
  - Tab/I로 배낭 창을 열고 닫는다. Esc는 창을 모두 닫는다.
  - 칸 조작: 드래그 앤 드롭(옮기기, 합치기, 맞바꾸기), Shift+드래그(절반), 우클릭·더블클릭·Shift+클릭(반대 창으로), "모두 가져오기", 툴팁, 가득 참 메시지, 커서 힌트.
  - 창이 열린 동안에도 게임은 계속된다. 창 위의 클릭만 월드로 가지 않는다(`IHudArea`).
- 기존 자석 줍기(수확물 등)도 배낭으로 들어간다(`IItemReceiver`). 배낭에 자리가 없으면 끌어당기지 않고 바닥에 둔다.
- 데이터
  - `ItemDefinition`에 `displayName`, `description`, `icon`, `maxStack`을 더했다.
  - 기존 3종에 한국어 이름을 붙였다. 새로 고철, 볼트 묶음, 배터리, 회로 기판, 에너지 코어, 구급상자, 탄약을 만들었다.
  - 아이콘은 새 메뉴 Planting Day → Bake Item Icons로 구웠다(`Items/Icons/`).
- 글꼴: TMP Essentials를 가져왔다. Noto Sans KR(OFL) Regular·Bold를 `Assets/Fonts/NotoSansKR/`에 넣고 Dynamic TMP 폰트 에셋을 만들어 TMP 기본 폰트로 지정했다.
- 구조
  - 새 관리자 `LootManager`(Items 다음 순서)를 더했다. 새 계약 `IClickClaimer`, `IHudArea`를 더했다. `Player`는 HUD 부품을 이름으로 알지 않고 `IHudArea`로 모은다.
  - 걸어가서 행동하는 로직은 `ApproachOrder`로 뺐다. `PlayerFarming`은 아직 자기 코드를 쓴다.
- 확인
  - Edit Mode `PWTA.Game.Tests` 140개 통과. 새 테스트는 `InventoryTests` 6개, `LootTests` 6개, `ItemTests` 3개, `SpawnPointTests` 1개다. 처치 드롭·죽은 몬스터가 꺼짐을 기대하던 테스트는 잔해 기준으로 고쳤다.
  - Hillside Play에서 플레이어 앞의 로봇을 처치하고 열었다. 양쪽 창, 한국어 글자, 아이콘, 잔해 모양과 고리를 화면으로 확인했다. 모두 가져오기 하자 아이템 6개가 배낭에 들어가고, 잔해가 사라지고, 창이 닫혔다. 실제 마우스 클릭·드래그는 자동으로 돌리지 않았다(입력 장치 주입 없음).

## 2026-12-06 절차적 3D 잔디(Terrain 디테일 메시)와 잔디 충격파

- 잔디 충격파 여러 개, 총구 충격파, 캐릭터 밀기
  - 잔디 충격파를 한 번에 하나에서 8개(`GrassShockwaves`, 이전 `GrassShockwave`)로 늘렸다. 앞 파동이 퍼지는 동안 다음 파동이 와도 끊기지 않고, 겹치는 곳의 미는 힘은 더해진다(Max Bend로 제한). 자리가 차면 가장 먼저 끝날 파동이 자리를 내준다. 바로 앞에 넣은 "더 센 파동이 움직이면 약한 착탄은 건너뜀" 규칙과 `GrassWaveMoving`은 필요 없어져 지웠다.
  - 유지(`GrassShockSettings.hold`): 같은 출처의 같은 파동이 유지 시간 안에 다시 오면 그 파동을 새 위치로 옮기고 유지를 늘린다. 기존 식생 충격파의 hold와 같은 방식이다.
  - 총 발사: `GunDefinition.fireGrassShock`(기본 0.7, 12 m/s, 0.8 m, 3 m, 유지 0.25초)을 `fireShock`과 같은 지점에서 보낸다. 출처는 쏜 쪽이다. 소총(0.12초 간격)과 포탑(0.06초)은 연사 동안 하나의 파동을 이어 가고, Robot Blaster(1.1초)는 발마다 새 파동이다. 기존 총 에셋 3개는 코드 기본값을 쓴다.
  - 캐릭터: 잔디 셰이더가 BotD 식생과 같은 `FoliageInteraction` 구간 전역값을 읽어 경로에서 밀리고 자국이 회복된다(새 머티리얼 값 `_PushBend` 0.9 rad). 새 매 프레임 코드는 없다. Robot Sphere Enemy 프리팹에 `FoliageInteractor`를 붙였다.
  - 밀기 슬롯 우선순위: 로봇에 interactor를 붙이자 로봇이 16마리까지 늘 때 슬롯 16개가 로봇으로 차서 플레이어 밀기가 빠졌다(먼저 등록된 interactor가 뒤로 밀리는 순서였다). `FoliageInteraction.Collect/Upload`가 렌더링할 카메라 위치를 받아 가까운 선분부터 슬롯을 주도록 고쳤다. BotD 식생에도 같이 적용된다.
  - 확인
    - 테스트: `ProceduralGrassTests` 다중 파동·유지·자리 양보 테스트로 고침, `FoliageEffectsTests.WhenSlotsRunShortTheSegmentsNearestTheCameraAreDrawn` 추가, `KillsImpactsAndShotsSendGrassWaves`(이전 처치/착탄 테스트 대체). MapTool 77개(캡처 제외), `PWTA.Game.Tests` 101개 통과.
    - GPU(위에서 본 잔디 포기의 무게중심 이동): 파동 하나는 바깥으로, 두 번째 파동이 오면 첫 파동의 +x 이동이 이어진 채 두 번째 중심의 반대쪽(−z)이 더해졌다. 유지 없는 파동은 0.9초에 이미 되돌아가고, 유지 1초 파동은 0.9초에도 눌려 있었다. 가라앉은 뒤 0. 0.3 m 옆에 선 interactor는 반대쪽으로 밀었다.
    - Hillside Play: 소총 발사마다 잔디 파동이 쌓여 3개까지 함께 있었고, 가라앉은 뒤 0이 됐다. CLI 호출 간격(0.85초)이 유지 0.25초보다 길어 연사 이어 가기는 Play에서 확인하지 못했다(단위 테스트로 확인). 로봇 16마리에서도 업로드된 밀기 구간 중 플레이어 위치에 있는 것이 계속 있었다. Play를 끝내니 파동 전역값이 0, 씬 변경 없음.
  - API 이름: `FoliageEffects.GrassShock` → `GrassWaves`, `GrassShockwave.Response` → `GrassShockwaves.Lean`, `Push/ArrivalTime`은 파동 번호를 받는다. `EffectManager.GrassShock`은 출처 인자를 받는다. 셰이더 전역값은 배열(`_GrassWaveCenters/Params/Holds`, `_GrassWaveCount`)이 됐다.

- 잔디 충격파를 게임에 연결
  - 몬스터 처치: 몬스터 중심에서 `effectSettings.grassShock`(세기 1, 8 m/s, 폭 1.5 m, 반경 12 m)을 보낸다. 언제나 이전 파동을 교체한다.
  - 총알 착탄(`ImpactWave`, 0.25초 간격 제한 그대로): 새 설정 `impactGrassShock`(세기 0.5, 10 m/s, 폭 0.8 m, 반경 4 m)을 함께 보낸다. 셰이더는 파동 하나만 가지므로, 더 센 파동이 아직 움직이면 보내지 않는다. 같은 세기 이상이면 새 것이 교체한다.
  - 디버그 F 키/가운데 클릭(`PlayerDebugTools`): 기존 식생 충격파와 함께 월드의 `GrassShock`을 커서 위치에 보낸다. 입력 설정은 바꾸지 않았다.
  - 총 발사(`FireWave`)는 연결하지 않았다. 연사마다 파동이 바뀌어 잔디가 계속 눌린 채 끊겨 보이기 때문이다(기존 식생 충격파의 hold 같은 기능이 잔디 쪽에는 없다).
  - `EffectManager.GrassShock`은 이제 bool을 돌려주고, 다른 자동 효과처럼 Play에서만 셰이더 전역값을 올린다(에디터 모드 월드가 씬에 Foliage Effects를 만들지 않게).
  - 확인: 테스트 `AKillSendsAGrassWaveThatImpactsDoNotCutOff` 추가, `PWTA.Game.Tests` 101개 통과. Hillside Play에서 로봇을 처치하니 전역값이 그 위치·시각·(1, 8, 1.5, 12)로 바뀌었다. 0.85초 뒤 착탄은 식생 파동만 냈고, 처치 파동이 끝난 뒤의 착탄은 (0.5, 10, 0.8, 4) 파동을 냈다. Play를 끝내니 전역값이 0으로 돌아왔다.

- 실행 중 잔디 품질 조절(옵션 메뉴용 API, UI는 없음)
  - `GrassQuality`(밀도 비율·거리·잔디 그림자, 프리셋 Low/Medium/High), `GrassQualityControl`(지형과 잔디 머티리얼에 적용·복원), 게임 관리자 `GraphicsOptionsManager`(`World.Graphics.SetGrass`), Game World 설정 `graphicsOptions.grass`(기본 High)를 추가했다.
  - 그림자는 머티리얼의 ShadowCaster 패스를 끄는 방식이다. 측정해 보니 프리팹 그림자를 끈 것과 비용이 같았다(밀도 1에서 1.95 ms 대 1.86 ms). 지형 데이터나 프리팹은 바꾸지 않는다.
  - 고친 점: 월드는 씬이 로드되는 중(Awake)에 시작하고, 그때는 씬 오브젝트를 찾을 수 없다. 처음 버전은 지형을 0개 찾았다. 이제 씬 로드가 끝난 첫 틱에 적용한다.
  - 확인: 테스트 4개 추가(`GrassQualityTests` 3, `GraphicsOptionsTests` 1). `PWTA.Game.Tests` 100개, MapTool 74개 통과(캡처 테스트 제외). Hillside Play에서 Low/Medium/High를 바꾸는 즉시 지형 밀도·거리·그림자 패스가 바뀌었고, Play를 끝내자 저작값(1, 80 m, 그림자 켬)으로 돌아왔다. 씬과 머티리얼에 남은 변경은 없었다.

- 남은 항목 확인(시험 씬)
  - 화면 가장자리: Terrain이 디테일 패치를 컬링할 때 쓰는 bounds는 인스턴스 변환 × 저장된 메시 bounds의 합집합과 5 mm 안에서 같았다(넓히지 않은 메시라면 16.202 m, 실제 16.583 m). 그래서 휜 잎을 위해 넓힌 bounds가 그대로 쓰인다.
    - 같은 시점을 전체 화면과 패치 경계에서 자른 화면으로 그려 비교했다. 평상시 0 px, 충격 중 1~42 px(약 9,000 px 중) 차이였다. 차이는 두 렌더 사이에 파동이 움직인 탓이고, 잘린 쪽이 오히려 잎이 많았다. 일찍 사라지는 잎은 없었다.
  - 그림자: 흰 바닥 위 포기 5개를 위에서 그렸다. 충격 때 잎이 +z로 휘면 그림자 끝도 +z로 휘었다. 파면이 아직 닿지 않은 포기는 그림자도 그대로였다. ShadowCaster가 같은 변형을 쓴다.
  - TAA: 게임에서 쓰지 않는다(카메라 AA 없음, MSAA 1, 렌더 스케일 1). 잔디에 모션 벡터 패스가 없어도 번지지 않는다.
  - 성능(RTX 5070 Ti, D3D12, 에디터, 1920×1080 쿼터뷰, SSAO·그림자 켬, GPU 완료까지 대기, 3회 중앙값)
    - 시험 지형 48×48 m 전체: 포기 60,206개(약 26개/m²), 77삼각형씩 약 4.6M 삼각형.
    - 잔디 비용은 약 4.1 ms다. 밀도 0.5이면 약 1.0 ms, 잔디 그림자를 끄면 약 1.9 ms다(밀도 0.5에서 0.75 ms).
- 포기 모양 수정: 풀잎을 12개에서 7개로 줄이고, 뿌리 폭을 2.2~3.2 cm에서 5~7.2 cm로 넓혔다. 포기 반경은 9 cm에서 11 cm로 늘렸다. 정점은 156개에서 91개로, 삼각형은 132개에서 77개로 줄었다. 메시 에셋은 다시 만들었고 GUID는 그대로다. `ProceduralGrassTests` 8개가 통과했다.

- Unity 6000.6.9f1, URP 17.6.0(Forward+, SSAO, 안개 ExponentialSquared)에 맞췄다.
- 재사용한 것
  - 시계: `FoliageClock`(Play `Time.time`, 에디터 실제 시간). URP가 `_Time`에 쓰는 값과 같다.
  - 소유자: 씬별 `FoliageEffects`(`GrassShock` 추가).
  - 호출부: 게임의 `EffectManager`(`GrassShock` 추가).
- 새로 만든 것: 셰이더 `Planting Day/Procedural Grass`, 공유 메시·머티리얼·디테일 프리팹, `GrassShockwave`(한 번에 하나), `GrassShockTester`, 메뉴 `Map Tool/Procedural Grass/*`, 시험 씬. 자세한 내용은 [map-tool-spec.md](map-tool-spec.md) "식생 → 절차적 잔디"에 있다.
- 쓰지 않은 것
  - BotD 바람(`BotD_Wind_ShaderGraph.cginc`): 피벗을 버텍스 컬러에 굽는 나무·풀 카드용이다. 바람 상태를 정적 싱글턴 `WindControl`이 올리는데, 이 씬들에는 그 오브젝트가 없다.
  - `SealM2_Grass`: 알파 카드 잔디이고 맵 레이어 렌더러 전용이다.
  - 그래서 바람은 잔디 머티리얼 값으로 따로 둔다. 기존 4개짜리 충격파(`FoliageShockwaves`)와 전역 이름이 겹치지 않는다.
- Hillside House Mudflat 지형(`Terrain.asset`)에 잔디를 디테일 0번으로 등록만 했다. 칠하지 않았다(칠한 칸 0). 디테일 해상도가 0이라 512(32칸 패치)로 빈 맵을 만들었다.
- 확인(Unity에서)
  - Edit Mode 테스트 `ProceduralGrassTests` 8개 통과. 전체 결과: `PWTA.Game.Tests` 99개, MapTool 71개 통과. MapTool은 GPU를 멈추는 `MapCaptureTests`를 제외했다.
  - GPU 측정: 실제 셰이더로 그린 위에서 본 화면에서 잎 무게중심 이동을 쟀다. 8 m/s, 폭 1.5 m, 반경 12 m.
    - 0.45초: 4 m 잎 0. 0.58초: 4 m 잎이 바깥으로 +0.078 m.
    - 0.95초: 8 m 잎 0. 1.08초: 8 m 잎 +0.077 m.
    - 이때 4 m 잎은 −0.029 m로, 약한 반동이다.
    - 90° 돌리고 1.4배 키운 인스턴스, 200° 돌리고 0.8배 줄인 인스턴스도 중심 바깥으로 휘었다.
    - 중심의 포기는 NaN이 없었고 거의 움직이지 않았다(±0.002 m). 13 m 포기는 0이었다. 4초 뒤에는 모두 처음 자세였다.
    - 연속 두 번 호출: 두 번째 중심에서 바깥으로만 휘었고, 첫 충격은 남지 않았다.
  - Play: 일부러 남겨 둔 이전 충격 전역값이 Play 첫 프레임(t=0.02)에 0이었다. 테스터 충격은 t=3.00, 6.00에 올라갔다. Play를 끝내자 0으로 돌아왔다.
  - 시험 씬에서 Terrain이 GPU 인스턴싱으로 잔디를 그리는 것과 링 모양 파면을 캡처로 확인했다. 그림자·DepthNormals 패스 컴파일 오류는 없었다.

## 2026-12-06 플레이어 동적 로딩(Player Spawn Point)

- 플레이어를 씬에 놓지 않는다. `PlayerSpawnPoint`(`Spawning/`)를 새로 만들었다. Play가 시작되면 Game World의 `CharacterManager`가 Awake에서 포인트 위치에 플레이어 프리팹 복사본을 만든다. 방향은 포인트의 yaw를 따르고, 복사본은 포인트의 부모(맵 루트) 아래에 둔다. 로컬 플레이어로 넣는다(`SpawnLocalPlayer`).
  - 씬에 이미 놓인 플레이어가 있으면 만들지 않는다. Pine Forest Test는 아직 놓인 플레이어를 그대로 쓴다.
  - `Player.JoinWorld`는 자기를 만든 월드가 있으면 그 월드를 쓴다.
- `map_add_play_tester`와 Workspace의 "Add play tester" 버튼은 이제 플레이어 대신 `Player Spawn Point`를 놓거나 옮긴다. 씬에 놓인 플레이어는 되돌릴 수 있게 지운다. 결과에 `playerPrefab`, `removedPlacedPlayers`가 붙는다. Play 전 그리드 굽기는 스폰 포인트가 있는 맵도 대상이다. `Place Cover Walls Near Player`는 스폰 포인트 둘레에 벽을 놓는다.
- Hillside House Mudflat
  - (37, 60)에 놓여 있던 플레이어("Monster Spawn Point"라는 이름의 PlayerCharacter 인스턴스)를 지웠다.
  - Foremans Cottage 앞마당 (64, 8.85, 107)에 `Player Spawn Point`를 놓았다. 집 길 쪽(yaw 180)을 본다. 네비게이션 plaza (64, 106) 바로 옆이고 그리드에서 걸을 수 있는 칸이다.
  - 되돌린 식생 복원 때 남은 빈 `FoliageManager` 오브젝트(스크립트 없음)도 지웠다.
- 확인
  - 테스트: `PWTA.Game.Tests` 99개 통과(`PlayerSpawnPointTests` 2개 추가). `MapPlayTesterTests` 2개 통과(스폰 포인트 기준으로 고침).
  - Hillside Play: 플레이어 1명이 (64, 8.91, 107)에 맵 루트 아래로 들어왔다. 콘솔 오류는 없었다. "오디오 리스너 2개" 로그는 씬의 태그 없는 `Camera`와 Game Camera 때문이다. 이번 변경 전부터 있던 상태다.

## 2026-12-06 지형 텍스처 stylized realism 보정(`Assets/Maps/Surfaces`)

- BaseColor 15장, Normal 5장을 덮어썼다. 파일 이름, 경로, 해상도(2048), 8비트 RGB, JPEG 양자화 테이블과 서브샘플링, `.meta`와 GUID는 그대로다. 재질, 셰이더, 임포트 설정, TerrainLayer는 바꾸지 않았다.
- 방법(타일 텍스처라 반대쪽 가장자리를 이어 붙여 필터링)
  - BaseColor: 휘도를 기준(guide)으로 한 guided filter를 2 px과 6 px 반경에 적용했다. 국소 대비가 재질 자체 분포의 상위 20~30%를 넘는 곳(자갈 윤곽, 균열, 잎 가장자리)은 그대로 둔다. 그보다 약한 사진 특유의 미세 명암만 40~58%(2 px), 75~88%(6 px)로 줄였다. 색차 미세 변화는 휘도보다 15% 더 줄였다. 국소 평균은 유지되므로 색조, 팔레트, 큰 패턴은 바뀌지 않는다. 강도는 재질 종류(암반, 자갈, 강바닥, 타일, 이끼, 낙엽, 지의류, 풀, 미장벽)별로 다르다.
  - Normal: 벡터로 디코딩해 기울기(x/z, y/z)에서 같은 방식으로 줄이고, 다시 정규화한 뒤 원래 축 규약으로 인코딩했다. 2 px 이하 미세 요철이 기울기 에너지의 62%를 넘는 세트에만 적용했다(Forest Floor, Bamboo Mixed Mossy, Mossy Forest Floor, Mossy Riverbed, Road pbjh70). Roughcast Wall의 오돌토돌한 요철은 그 재질의 특징이라 남겼다.
  - 검사를 통과하지 못하면 한 단계 약하게 다시 했다(최대 두 번). Floor Tiles BaseColor와 Gravel Fine 05 BaseColor는 한 단계 약하게 반영했다. Floor Tiles Normal은 가장 약한 설정에서도 요철이 27% 줄어 반영하지 않았다.
- 바꾸지 않은 것
  - AO, Bump, Cavity, Displacement, Gloss, Roughness, Specular, Transmission: 어떤 재질이나 TerrainLayer도 참조하지 않는다. 지형 마스크는 `Map Resources/Ground/<레이어>/<레이어> Mask.png`에 이미 구워져 있다(범위 밖).
  - `uncut_grass_ngspm0_2k`: 사용자가 작업 중인 변경이 있어 건드리지 않았다.
  - `concrete_tedldazc`, `concrete_tedldijc`의 MR 맵: 3D 에셋용 표면 결함(imperfection) 데이터 맵이다. 색상 텍스처가 없고 참조도 없다. Road pbjh70의 ORM도 데이터 맵이라 두었다.
- Road pbjh70 TerrainLayer는 `Map Resources/Ground/Road pbjh70/`의 복사본(Diffuse/Normal png)을 쓴다. 그래서 Surfaces의 `T_pbjh70_2K_B/N.png` 보정은 그 레이어에 반영되지 않는다.
- 확인
  - 15개 BaseColor: 256 px 축소본 상관 0.996 이상, 대비 0.92 이상 유지. 강한 경계의 기울기 81~91% 유지. 미세 대비는 64~82%로 줄었다. 평균색 ΔE는 0.4 이하, 평균 채도(Lab C*)는 0.94~1.01배다.
  - 2×2 반복의 경계 단차는 원본 대비 +5% 이내였다. 위상상관으로 잰 특징 위치 이동은 0.01 px 이하다.
  - Normal: 벡터 길이 오차 0.01 이하, 원본과 X/Y 상관 0.97 이상, 평균 방향 변화 0.003 이하.
  - Unity: 다시 임포트한 뒤 텍스처 141개 2048×2048 로드, 콘솔 오류 0. GPU 리드백이 새 파일과 일치함을 확인했다(평균 차 1.4~2.1, 옛 파일과는 2.2~4.6).

## 2026-12-05 연사 중 풀이 누운 채로 있게(충격파 유지)

- 문제: 포탑(Turret MG, 1000 rpm)이 쏘면 한 발마다 따로 감쇠 진동하는 충격파가 생겼다. 서로 다른 위상의 파동 4개가 겹쳐 풀이 떨렸고, 사격이 멈추면 0.2초 만에 일어섰다. 착탄 충격파가 4칸을 채우면서 가장 오래된 발사 충격파를 밀어내기도 했다.
- `FoliageShock.hold`(초) 추가. `FoliageShockwaves.Trigger(…, hold)`
  - 식물은 첫 기울기(1/4 주기)에서 `hold`만큼 머문다.
  - 같은 설정의 충격파가 유지 시간 안에 다시 오면 새로 만들지 않는다. 기존 충격파의 시작점을 새 발로 옮기고 유지를 늘린다.
  - 사격이 멈추면 머물던 자세에서 이어 한 번 되튀며 감쇠한다. 셰이더(`BotD_Wind_ShaderGraph.cginc`의 `_ShockwaveHold`, `GetShockwave`)와 C#(`PlantTime`)이 같은 식이다.
- 붙잡힌 부분은 잎 떨림 증폭에서 빼고, 눌린 만큼 떨림을 줄였다(단일 피벗 풀, 나무 lv1 잎).
- 자리가 차면 가장 오래된 것이 아니라 가장 먼저 끝날 충격파를 밀어낸다. 착탄 충격파끼리 교체되고, 오래 붙잡는 발사 충격파는 남는다.
- Turret MG의 `hold`는 0.45초다(연사 간격 0.06초). Rifle은 0이라 전과 같다.
- 확인
  - 셰이더 식 그대로 계산(풀 반응값, 포탑에서 4 m)
    - 연사 중 기울기: 3.27~5.48 사이로 출렁이던 것이 2.51로 고정됐다.
    - 멈춘 뒤 0.1 아래로 돌아올 때까지: 0.22초에서 약 0.75초로 늘었고, 한 번 되튄다.
  - Hillside Play: 포탑 연사 동안 발사 충격파 하나가 이어졌다(유지 7.6초에서 10.2초로 늘어남). 나머지 세 칸은 착탄 충격파였다. 셰이더 컴파일 오류와 콘솔 오류는 없었다.
  - 테스트: `PWTA.Game.Tests` 97개, `FoliageEffectsTests` 6개 통과(3개 추가).

## 2026-12-05 총알 프리팹 분리

- 총알을 프리팹으로 뺐다(`BulletModel`, `Assets/Weapons/Bullets/`). 프리팹은 겉모습(몸체 렌더러, 트레일, 불꽃 색)을 갖고, 데미지·속도·사거리 같은 탄 스펙은 `ProjectileDefinition` 에셋을 참조한다.
  - 기본 프리팹: Rifle Bullet, Heavy Bullet. 모양과 색은 예전 탄 에셋의 겉모습 값으로 만들었다. 몸체·트레일 머티리얼도 같은 폴더의 에셋이다.
  - `ProjectileDefinition`에서 겉모습 필드(`emission`, `trailColor`, `trailTime`, `trailWidth`, `size`, `bodyWidth`)를 지웠다. 트레일 시간과 폭은 프리팹의 `TrailRenderer`에서 정한다.
- 어떤 총알을 쏠지는 든 쪽의 인스펙터에서 고른다. 총 스펙(`GunDefinition`)의 `projectile` 필드는 지웠다(머리글 번호가 하나씩 당겨졌다).
  - 무기 프리팹 `HeldGun.bullet`: K17, Rifle → Rifle Bullet
  - 포탑 `Turret.bullet`(`Turret.Create`의 `bullet` 인자): Hillside House Turret → Heavy Bullet
  - 로봇 `RobotSphereEnemy.bullet`: Robot Sphere Enemy → Rifle Bullet
  - 비우면 월드의 기본 총알(`ProjectileManager.DefaultBullet`)을 쏜다.
- 런타임: `new Gun(definition, holder, bullet, seed)`. `Gun.Bullet`이 프리팹이고 `Gun.Projectile`은 그 프리팹의 탄 스펙이다. `ProjectileManager.Fire(BulletModel, …)`는 프리팹 복사본을 프리팹별 풀에서 꺼내 쏜다(`BulletCopies`). `ProjectileLook`은 없앴다.
- 총·탄 에셋을 다시 저장해 지운 필드를 정리했다. 테스트 97개 통과(`BulletTests` 3개 추가). Hillside Play: House Turret이 Heavy Bullet(60 m/s)로 쏘고, 플레이어 총은 Rifle Bullet, 풀에 두 프리팹의 복사본만 있음, 콘솔 오류 없음.

## 2026-12-05 총 스펙에 탄 퍼짐 추가(포탑 3°)

- `GunDefinition.spread`(도, 0~30, 기본 0): 탄마다 조준에서 최대 그 각도까지 원뿔 안으로 무작위로 벗어난다. `Gun.TryFire`가 `Gun.Scatter`로 방향을 정한다. 인스펙터 머리글은 "4. Recoil and spread"다.
- 총 스펙이라 그 총을 든 모든 사수에 적용된다. Turret MG만 3°로 정했다(20 m에서 약 1 m, 50 m에서 약 2.6 m). Rifle(플레이어는 조준 흔들림이 퍼짐 역할)과 Robot Blaster는 0이다.
- `Gun`에 퍼짐 난수용 `seed` 인자를 더했다(테스트용, 생략하면 총마다 다른 패턴).
- 테스트 94개 통과(퍼짐 분포, 에셋 값 2개 추가). Hillside Play 30초: House Turret이 Turret MG(퍼짐 3°)로 261발 쏘고 12킬, 콘솔 오류 없음.

## 2026-12-05 사격 밀림 제거, 자동 장전 모션 수정

- 쏠 때 몸이 뒤로 밀리던 기능을 없앴다. 미는 대상이 플레이어뿐이었으므로 경로 전체를 지웠다.
  - `GunDefinition.kickback`
  - `IGunHolder.ApplyRecoil`, `Player.ApplyRecoil`
  - `PlayerMovement.Push`와 밀림 감쇠
  - `PlayerMovement.Settle(dt)`는 `Settle()`이 되었다.
- 총 에셋(Rifle, Robot Blaster, Turret MG)을 다시 저장해 `kickback` 값을 정리했다. 조준 반동(`aimKick`)은 그대로다.
- 자동 장전 모션
  - 원인: 마지막 탄을 쏘면 `Gun.TryFire` 안에서 장전이 시작되고(`PlayerBody.Reloading`: Fire 트리거 지움, Reload 트리거 켬), 그 뒤 `Player.Shoot`이 `PlayerBody.Fired`로 Fire 트리거를 다시 켰다. 그 프레임에 Any State → Reload로 들어가도, 남은 Fire 트리거 때문에 다음 프레임에 Any State → Fire가 장전 클립을 끊었다. 수동 장전(R)은 이 순서가 없어 정상이었다.
  - 수정: 장전이 재생 중이면 `Fired`가 Fire 트리거를 켜지 않는다(`PlayerBody.FireRestartsPose`).
  - Play 확인(Hillside, 30발 연사): 장전 시작 0.15초 뒤 Reload 상태로 들어가 2.2초 동안 클립이 0→1.00으로 끝까지 재생되고 Hold로 돌아간다. 콘솔 오류 없음.
- 테스트 92개 통과(밀림 테스트 1개 삭제, 장전 트리거 규칙 테스트 1개 추가).

## 2026-12-05 Game World의 몬스터 스폰 제거

- Game World가 첫 프레임에 플레이어 주변으로 몬스터를 내던 기능(`MonsterSettings.count` 8기, `spawnDistance` 10~30 m)과 죽은 몬스터를 3초 뒤 되살리던 기능(`respawnDelay`)을 없앴다. 몬스터는 이제 스폰 포인트(`MonsterSpawnPoint`)에서만 나온다. 스폰 포인트가 없는 씬에는 몬스터가 없다.
- 지운 것
  - `GameWorld`: `spawnMonstersOnStart`, `SpawnsMonstersOnStart`, `SpawnsGlobally`, `Create`의 `spawnMonsters` 인자
  - `MonsterSettings`: `count`, `spawnDistance`, `respawnDelay`
  - `MonsterManager`: `Spawn(count, kind, health)`, 부활 대기열
  - `WorldGround.FindSpawnPoint`, `SpawnManager.HasPoints`
- 남긴 것: `MonsterSettings.kinds`(종류를 정하지 않은 스폰 포인트가 고름), `homePlacement`. `MonsterManager.SpawnAt`에 `health` 인자를 더했다.
- `Game World.prefab`을 다시 저장해 지운 필드의 값을 정리했다.
- 테스트: `Monsters.Spawn` 대신 원점에 만드는 `TestMonsters.Spawn`을 쓴다. `MonsterTests`는 전역 생성 위치와 3초 부활 대신, 테스트가 정한 자리에서 배회, 죽은 뒤 그대로 남음, `Respawn` 뒤 그리드 표식 복구를 확인한다. 92개 통과.

## 2026-12-05 흔들림을 크로스헤어 대신 조준선으로 표시

- 크로스헤어는 커서 자리에 고정하고 흔들리지 않는다. 흔들림은 조준선(`GunSights`)이 보여 준다. 조준선은 이미 흔들린 조준점(`aim.Point`)을 가리키고 있었으므로, 탄이 가는 방향 그대로다.
- 커서 자리에 그리던 옅은 점은 크로스헤어와 겹치므로 없앴다(`Crosshair.cursorDot` 필드 삭제). 틱 간격은 지금의 흔들림 폭을 계속 보여 준다.

## 2026-12-05 반동이 탄을 실제로 퍼뜨리도록 수정

- 문제: 크로스헤어는 흔들리는데 탄은 한곳으로 날아갔다. 반동이 화면 위쪽으로 튀었는데, 카메라가 땅을 내려다보므로 화면 위쪽은 같은 사격선의 더 먼 지점이다. 탄의 수평 방향이 바뀌지 않았다(1920×1080, 55° 카메라에서 0.01° 미만). 서 있을 때의 흔들림을 없앤 뒤로는 이 반동만 남아 더 잘 드러났다.
- 수정: `AimSway.Kick(amount, braced, aimLine)`이 화면의 사격선(총구 → 커서)에 수직으로, 무작위 쪽에 50~100% 크기로 튄다. 사격선을 따라서는 20%만 튄다. 같은 조건에서 한 발에 탄 방향이 1° 넘게 바뀐다.
- 남은 동작: 커서가 몬스터 위에 있으면 조준점은 몬스터 가운데라(`PlayerAim`), 흔들린 크로스헤어가 실루엣 안에 있는 동안은 탄이 모두 가운데로 간다.
- 테스트 92개 통과(`UnderACameraLookingDownTheKickTurnsTheShot` 추가).

## 2026-12-05 서 있을 때의 조준 흔들림 제거

- `AimSwaySettings.stillSway`(서 있을 때 ≈4 px 떠돎)를 없앴다. 느낌이 좋지 않다는 피드백이다. 이제 서 있으면 반동만 있고, 떠도는 흔들림은 움직일 때만 생긴다(`moveSway` × 속도 비율^1.3, 엄폐 중 ×0.35).

## 2026-12-05 조준 크로스헤어와 흔들림

- 커서 대신 화면 공간 크로스헤어(`Crosshair`)를 그린다. 가운데 점과 네 갈래 틱이고, 대상 위면 빨강, 장전 중이면 흐리다. 실제 마우스 자리에는 옅은 점이 남는다. 커서가 게임 위에 있으면 시스템 커서를 숨긴다.
- 조준이 흔들린다(`AimSway`). 엄폐 중이 가장 안정되고(×0.35), 빨리 달릴수록 크게 떠돈다(정지 ≈4 px, 달리기 최고 ≈50 px, 1080p). 틱 간격이 그 폭만큼 벌어진다.
- 쏠 때마다 조준이 위로 튄다. 크기는 총 스펙 `GunDefinition.aimKick`(기본 0.015 화면 높이 ≈ 16 px)이고 초당 7배 비율로 돌아온다. 엄폐 중에는 0.35배다.
- 탄은 흔들린 조준점으로 날아간다(보이는 것 = 실제). 이전에는 커서로 정확히 날아갔다. Ctrl+클릭 경로와 충격파는 원래 커서 자리를 쓴다.
- 조정값은 `Player` 인스펙터의 `Aim Sway`와 총 에셋의 `aimKick`이다. HUD에 `Aim: sway … px · kick … px · braced` 줄을 넣었다.
- 테스트 `AimSwayTests` 7개, `PWTA.Game.Tests` 91개 통과.
- Play에서 확인(1920×1080): 정지 시 흔들림 폭 4.3 px, 연사 중 반동 17~30 px. 크로스헤어를 쓰는 동안 시스템 커서가 숨겨진다. 이동·엄폐별 값은 사용자가 직접 조작하던 중이라 따로 재지 못했다(되돌아옴은 테스트로 확인).

## 2026-12-05 몬스터 스폰 포인트

- 맵에 놓는 `MonsterSpawnPoint`를 추가했다. GameObject → Planting Day → Monster Spawn Point로 Scene 뷰 가운데 지면에 놓는다.
- 사각 영역(`size`)은 오브젝트를 중심으로 Y 회전을 따른다. 선택하면 Scene 뷰에서 변을 끌어 조정한다(Undo 지원). 기즈모는 외곽선, 옅은 면, 정면 화살표, 종류·빈도 라벨이고, 선택하면 활성 반경 원이 보인다.
- 인스펙터: 종류와 가중치(`kinds`, 비면 월드 종류), 시작 수, 간격, 동시 최대, 총 한도(0 무제한), 활성 반경(0 항상).
- 씬에 포인트가 있으면 Game World의 첫 프레임 스폰과 부활은 멈춘다(`GameWorld.SpawnsGlobally`). 포인트가 낸 몬스터(`Monster.Spawner`)는 포인트가 간격대로 같은 몸을 영역 안에서 되살린다.
- 새 관리자 `SpawnManager`(`world.Spawns`)를 틱 순서 맨 끝에 두었다. `MonsterManager`에 `SpawnAt`, `Respawn`을 더하고 기존 `Spawn`과 생성 코드를 나눠 쓴다.
- 빈도 규칙(`SpawnSchedule`), 영역(`SpawnArea`), 가중치 선택(`SpawnKind.Pick`)은 장치 없이 테스트한다(`SpawnPointTests` 10개). `PWTA.Game.Tests` 84개가 모두 통과한다.
- Hillside에서 확인(저장하지 않음): 포인트 두 개(A: Robot Sphere, 6×10 m, 2개·4초·최대 3 / B: 월드 종류, 1개·3초·최대 2·총 5·반경 20 m)를 놓고 Play했다. 전역 몬스터는 0기였고, 포탑이 44초 동안 계속 처치하는 사이 A는 13번 냈고 B는 5번에서 멈췄다. 콘솔 오류는 없었다.

## 2026-12-05 무기 원점을 오른손 그립으로 통일(K17 기준)

- 규칙: 무기 프리팹의 원점은 오른손 그립(손잡이를 쥔 손목의 IK 지점), +Z는 총구, +Y는 위다. 오른손 IK 목표는 캐릭터가 갖고, 무기는 원점을 그 목표에 맞춰 붙는다. 무기는 왼손 그립(`Left Hand IK Target`)만 정한다.
- `HeldGun`의 `rightGrip` 필드를 없앴다. `Mount`가 무기를 오른손 목표 위치에 놓고, `LateUpdate`는 원점을 손목(`Rifle Carry Socket`)에 맞춘다. 이전처럼 오른손 그립만큼 되돌리는 계산은 없어졌다. `ArmIkTargets.Grip(right, left)`는 `GripLeft(left)`로 바꿨다(오른손 목표는 건드리지 않음).
- `K17.prefab`(사용자가 만든 것)을 규칙에 맞췄다.
  - FBX는 총구가 −X이고 원점이 모델 아래 가운데다. `k17pdw`를 Y 90° 돌리고 (0.016, −0.128, 0.188)로 옮겼다.
  - 원점은 손잡이 가운데(모델 x 0.135, 사용자가 둔 오른손 목표 위치)에서 5.3 cm 뒤, 총열 축에서 8.6 cm 아래다. Rifle의 손목·손잡이·총열 관계를 그대로 옮긴 값이다.
  - 총구는 (0.009, 0.082, 0.538), 왼손은 총열 덮개 위 (−0.048, 0.032, 0.374)다(눈대중 값, 프리팹에서 다듬으면 된다). 프리팹 안의 오른손 목표는 지웠다.
- `Rifle.prefab`의 부품 전체를 옛 오른손 목표만큼(−0.207, 0.072, −0.175) 옮겼다. 손에 든 모습은 이전과 같다.
- 플레이어 프리팹과 새 플레이 테스터의 기본 무기를 `K17.prefab`으로 바꿨다. K17의 스펙은 사용자가 지정한 대로 `Rifle.asset`을 쓴다.
- Play에서 확인: 두 무기 모두 원점이 오른손에, 왼손 그립이 왼손에 0.000 m로 붙는다. K17은 조준 시 어깨 높이에서 수평이다.

## 2026-12-05 무기를 캐릭터에서 별도 프리팹으로 분리

- 소총을 `Character.prefab`에서 꺼내 `Assets/Weapons/Prefabs/Rifle.prefab`으로 옮겼다. 모형(Rifle Mockup)의 부품과 총구, Point Light는 그대로다.
- 무기 프리팹의 루트 컴포넌트 `HeldGun`(`HeldRifle`의 이름과 위치를 바꿈, GUID 유지)이 총 스펙 `GunDefinition`(Rifle.asset), `muzzle`, 양손 그립(`Right/Left Hand IK Target`), `muzzleFlash`, `flashSeconds`를 갖는다.
- `Player`의 `gun`(GunDefinition)과 `muzzleTransform` 필드를 없애고 `weapon`(무기 프리팹) 하나로 바꿨다. 런타임 총은 프리팹의 `definition`으로 만든다. 연사·탄창·반동·무게는 이전처럼 `GunDefinition`에 있다(포탑, 로봇도 그대로 쓴다).
- Start에서 `PlayerBody.Hold`가 무기를 Instantiate해 `Arm IK Targets` 틀의 원점에 붙이고, `ArmAim.Hold`가 무기 그립의 포즈를 양손 IK 목표에 복사한다. `player.Weapon`을 바꾸면 이전 모델을 지우고 새 무기를 든다.
- 무기 그립의 값은 이전 캐릭터 IK 목표의 값을 그대로 옮겼다(모형이 틀 안에서 원점에 있었으므로 같은 자세). Play에서 오른손 그립과 손목의 거리 0.000 m, 사격·섬광·HUD(`Rifle · 30/30 · 500 rpm · 4 kg`)를 확인했다.
- 오른손 운반 방향(`Rifle Carry Socket`)은 캐릭터 쪽 데이터라 캐릭터에 남기고 `ArmAim.carrySocket`으로 참조한다.
- 총구 섬광을 `PlayerBody`에서 `HeldGun`으로, 플레이어 쪽 총 상태(런타임 `Gun`, 든 모델)를 `Player`에서 새 `PlayerWeapon`(`player.Loadout`)으로 옮겼다.
- `map_add_play_tester`로 만든 플레이 테스터가 무기를 갖고 있지 않으면 Rifle.prefab을 넣는다.

## 2026-12-05 총알과 궤적을 가늘고 짧게

- 총알 몸체(캡슐)의 두께를 `ProjectileDefinition.bodyWidth`로 옮겼다. 이전에는 `Bullet`에 9 cm로 고정되어 있었다. 기본값은 3.5 cm(0.39배)다. 길이는 그대로 60 cm다. Heavy는 크기 1.3을 곱해 4.6 cm다.
- `Rifle Bullet`, `Heavy Bullet`의 궤적 두께(`trailWidth`)를 0.4배로 줄였다: Rifle 0.07 → 0.028, Heavy 0.1 → 0.04(크기 1.3을 곱하면 0.052).
- 궤적 길이를 절반으로 줄였다. 길이는 속도 × `trailTime`이므로 `trailTime`을 0.12 → 0.06초로 바꿨다. Rifle은 5.4 m → 2.7 m, Heavy는 7.2 m → 3.6 m다.
- `ProjectileDefinition`의 기본값(새 에셋, 에셋 없는 총)도 같은 값으로 바꿨다.

## 2026-12-05 낮은 벽 엄폐

- **벽과 엄폐 동작**
  - 1 m 높이의 엄폐 벽(`Assets/Map Resources/Cover Wall.prefab`)을 만들었다. Hillside의 시작 위치 주변에 4개를 세웠다(`Planting Day/Place Cover Walls Near Player`).
  - 플레이어가 벽 1 m 안에 들어가면 쪼그려 앉는다.
  - 이동 방향과 벽면 법선의 내적이 0.5 이상(벽에서 30° 이상 멀어지는 방향)이면 일어나서 떠난다. 그보다 작으면 웅크린 채 벽을 따라 걷는다.
  - 앉아 있는 동안 몸은 벽을 향한다. 오른쪽으로는 `Walk Crouching Right`, 왼쪽으로는 `Walk Crouching Forward Left`를 재생한다. 왼쪽 클립은 앞-왼쪽 45°로 걸으므로, 왼쪽으로 갈 때 몸을 45° 돌려 발걸음이 벽을 따르게 한다.
  - 엄폐 중 사격하면 0.2초 동안 일어선 뒤 쏘고, 사격을 멈추고 0.6초가 지나면 다시 앉는다.
- **앉아 있는 동안의 판정과 반동**
  - `Center`와 피격 캡슐이 낮아져, 벽 뒤에서는 로봇의 시야와 탄이 벽에 막힌다.
  - 엄폐 중에는 반동으로 밀리지 않는다.
- **애니메이터**: `Crouch` 매개변수를 추가했다. Locomotion에 `Crouch`, Actions에 `CrouchHold` 상태를 더했다. 둘 다 2D 블렌드 트리 `Crouch Move`(MoveX, MoveZ)를 재생한다.
  - 가운데 `Idle Crouching`(머리 1.0 m), 오른쪽 `Walk Crouching Right` (1.97, 0), 앞-왼쪽 `Walk Crouching Forward Left` (−1.39, 1.39). 좌표는 캐릭터에 클립을 재생해 잰 루트 모션 속도(m/s)다.
  - 웅크려 걷기는 루트 모션으로 움직인다(앉은 동안 코드로 옮기던 방식은 없앴다). `shuffleSpeed` 기본값은 클립 속도에 맞춰 1.97 m/s다.
  - Actions 레이어의 기본 가중치는 0이다. 장전할 때만 `PlayerBody`가 가중치를 1로 올리고(0.15초), 장전이 끝나기 0.15초 전부터 원래 가중치로 내린다. 가중치 0에서는 장전 모션이 보이지 않았다.
  - `MainCharacterSetup`이 클립을 다시 설정할 때 기존 프레임 범위를 유지한다. 이전에는 `Update Main Character Locomotion Clips`가 구르기 클립의 손질한 끝 프레임(55)을 62로 되돌렸다.
- **양팔 조준**: 일어서는 동안 양손이 미리 사격 자세(IK)를 잡는다.
  - 이전에는 첫 발이 `Hold` 자세의 총구 높이(약 1.0 m)에서 나가 벽 윗면에 걸렸다.
  - 이제 첫 발은 1.18 m에서 나가고, 이어서 1.41 m가 된다.
- **수정**: `MapNavActor`가 색인의 `RuntimeReset` 뒤에 다시 등록한다.
  - 씬을 열 때 `MapObjectRoot.OnEnable`이 등록을 지워, House Turret과 엄폐 벽이 그리드를 막지 않았다.
  - 고친 뒤 벽 칸이 닫히고, 플레이어는 벽면에서 0.4~0.6 m 앞에서 멈춘다.
- **Play 확인**(Hillside, 장치 없이 명령을 넣어 확인)
  - 벽 앞에 서면 `Crouch`·`CrouchHold` 상태이고 `Center`는 0.55 m다.
  - 사격하면 일어서서 쏘고 다시 앉는다.
  - 벽 따라 걷는 속도는 1.9~2.1 m/s다. 오른쪽은 몸이 벽을 향한 채, 왼쪽은 45° 돌아서 걷는다.
  - 벽에서 25°(내적 0.42)로 움직이면 엄폐를 유지하고, 35°(0.57)로 움직이면 떠난다.
  - 장전 중 Actions 가중치는 1.00, 끝나면 0.15초 안에 0으로 돌아간다. 가중치 0에서도 사격 때 양팔 IK가 걸려 첫 발 총구는 1.06 m에서 시작해 0.2초 뒤 1.27 m로 올라간다.

## 2026-12-05 제자리 회전과 조준선 간격

- Locomotion의 제자리 회전 상태를 제거하고 코드로 조준 방향을 맞춘다. 조준선은 몸에서 1 m 떨어진 지점부터 그린다.

## 2026-12-05 스페이스 구르기와 제자리 회전

- Space 입력으로 구르고, 제자리에서 조준 방향이 크게 바뀌면 좌우 회전 클립의 루트 모션으로 몸 방향을 맞춘다.

## 2026-12-05 로코모션 회전·구르기·사망

- 메인 캐릭터의 Locomotion에 좌우 회전, 구르기, 사망 클립과 상태 전환을 추가했다. 구르기는 XZ 루트 모션을 사용한다.

## 2026-12-04 조준선 시작 간격

- 총구 높이의 캐릭터 중심축에서 조준 방향으로 0.5 m 떨어진 지점부터 조준선을 그린다.

## 2026-12-04 조준선 높이

- 조준선 시작점은 캐릭터 중심축에 두고 애니메이션이 반영된 총구 높이를 따르게 했다.

## 2026-12-04 플레이어 피격과 조준선

- 플레이어 피격 시 위치를 밀던 반응을 제거했다. 조준선은 캐릭터 중심에서 시작한다.

## 2026-12-04 플레이어 총구 피벗과 섬광

- `PlayerCharacter`의 `Muzzle Transform`을 소총 모형의 총구에 연결했다. 총알은 총구 위치에서 조준점 방향으로 출발한다.
- 플레이어 조명을 총구 Point Light로 옮겼다. 발사가 성공할 때만 0.055초 켜지며 L 조명 토글을 제거했다.

## 2026-12-04 몬스터 길찾기 그리드 표식

- G 그리드의 Blocking 모드에서 몬스터 위치를 호박색으로 표시한다. 생성, 이동, 사망, 리스폰에 맞춰 표식이 갱신되며 경로는 표식을 통과할 수 있다.

## 2026-12-04 Robot Sphere 적

- 기본 몬스터를 `robotSphere` 프리팹을 사용하는 로봇 8기로 교체했다. 로봇은 Hillside의 `Foremans Cottage`를 향해 이동하며 대기·보행·접기·롤링·펼치기 애니메이션을 전환한다.
- 시야가 열린 경우 블래스터를 플레이어에게 겨누고 이동 중 사격한다. 탄이 플레이어 몸에 닿으면 피격 이펙트와 밀림이 적용된다.

## 2026-12-04 소총 모형과 양손 그립

- `Firing Rifle`의 4프레임을 기준으로 양손 IK 목표를 맞추고, 손잡이와 앞손 받침을 포함한 간단한 소총 모형을 만들었다.
- 평소에는 모형이 오른손을 따라가고, 사격 중에는 두 손이 그립에 붙으면서 총열이 조준 방향을 향한다.

## 2026-12-04 프리팹에 양손 IK 목표 저장

- `Character.prefab`에 양손 목표와 `Arm Aim` 연결을 저장했다. Prefab Mode에서 목표를 이동하거나 회전하면 Play 모드에 적용된다.

## 2026-12-04 양손 IK 목표 오브젝트

- Play 모드에서 각 손의 목표를 Hierarchy에서 선택해 편집할 수 있다. Scene 뷰에 목표 위치와 방향을 표시하고, 에디터 전용 `Preview Pose`로 발사 없이 팔 자세를 확인할 수 있다.

## 2026-12-04 사격 중에만 Humanoid 양팔 IK

- Unity Animator의 Humanoid IK에 양손 목표를 전달한다. 실제 발사에 성공하면 정지·걷기·달리기에서 보정이 적용되고, 대기·이동·장전 자세는 사격 보정 없이 재생된다.
- PWTA.Game Edit Mode 테스트 55개가 통과했다. Hillside에서 정지와 다섯 이동 프로필을 샘플링한 결과, 사격 중 양손 방향의 평균 오차는 각 프로필에서 1.5~6.4°였다. IK 전후 가슴·척추 회전 차이는 0°였고, 대기·장전 중 손 위치 차이는 0 m였다.

## 2026-12-04 양팔 조준 IK

- 기존 가슴·척추 회전 보정을 제거했다. 걷기와 달리기 중 양손이 조준선을 따라가도록 팔에 IK를 적용한다.
- 사격 때는 클립의 반동을 일부 살리고, 장전 중에는 IK를 풀었다가 장전 동작이 끝나면 다시 적용한다. `PlayerBody`의 `Arm Aim Weight`에서 보정 강도를 조절한다.
- 검증에서는 PWTA.Game Edit Mode 테스트 48개가 통과했다. Hillside Play Mode에서 조준점을 고정하고 대기·걷기·달리기·좌우 이동·후진을 샘플링했다. 안정 구간의 양손 방향 오차는 최대 0.03°였고 IK 전후 가슴 회전 차이는 0°였다.

## 2026-12-04: 상체 조준 IK — 이동 중에도 상체가 조준점을 본다

- **요청**: 이동할 때 상체가 더 고정되게. 이어서 조준점을 유지하도록 IK를 붙이자는 제안.
- **원인**: Actions 레이어가 상체 근육은 대기 자세로 덮는다. 하지만 마스크가 엉덩이를 덮지 않아 상체 전체가 엉덩이를 따라 돈다.
  - 대기 기준 가슴 방향: 걷기 15~23°, 달리기 −7~10°, 옆 달리기 50~62°.
- **시험한 것**
  - Actions 아래에 대기 상체를 일부 가중치로 덮는 Steady 레이어: 측정값이 기준과 소수점 셋째 자리까지 같았다. 가중치 1인 Override 레이어는 빈 상태에서도 아래 레이어의 상체를 가린다.
  - Actions 가중치를 0.5로 내려 클립 흔들림과 섞기: 달리기 가슴 흔들림이 47° → 29°였다. 대기 가중치 1(15.8°)보다 오히려 컸다.
  - 척추를 엉덩이/가슴의 평균 방향으로 되돌리는 감쇠: 달리기는 15° → 7°였다. 하지만 옆 달리기는 오히려 커졌고(14° → 15~19°), 상체가 조준과 상관없이 늦게 따라갔다.
  - 가슴을 대기 자세에 고정하는 조준 IK: 흔들림은 0이었다. 하지만 사격 클립의 앞숙임까지 지워 총이 16° 들렸다.
- **바뀐 것**
  - 새 `UpperBodyAim`(MonoBehaviour)과 `SpineAim`(일반 클래스): 엉덩이 기준 조준 IK. 내용은 [game-framework.md](game-framework.md) "상체 조준 IK"에 있다.
  - `PlayerBody`
    - `upperBodyAimWeight`(기본 1)를 더했다.
    - `Animate`가 조준점을 받는다(`Player`가 `PlayerAim.Point`를 넘김).
  - `MainCharacterSetup`: Actions의 기본 상태를 `Empty`에서 `Hold`(Rifle Idle)로 바꿨다. 이 Humanoid에서는 보이는 결과가 같고, 상체 자세를 명시한다.
- **검증**: 가슴 좌우 방향이 모든 이동에서 ±2° 안이다. 사격 손 높이각은 5° → 7°다.
- **테스트**: `PlayerMovementTests`에 `SpineAim` 테스트를 더했다. PWTA.Game.Tests 45개가 통과했다. 첫 실행에서 한 개가 실패했지만 다시 돌린 두 번은 모두 통과했고, 어느 테스트인지는 잡지 못했다.
- **남은 것**
  - 이동 중에도 Idle의 고개 돌림(약 40°)이 나온다.
  - 달리기의 앞숙임도 IK가 펴서 꼿꼿하게 달린다.
  - 둘 다 눈으로는 확인하지 않았다.

## 2026-12-04: 루트 모션 고침 — 걷기가 앞서 갔다 되돌아오던 문제

- **증상**: 걷기 애니메이션만 앞으로 갔다가 캐릭터 위치로 되돌아왔다.
- **원인**: Generic 아바타에 루트 모션 뼈가 없었다(`m_RootMotionBoneIndex` −1).
  - 셋업은 `ModelImporter.motionNodeName`만 넣었는데, Rig 탭의 Root node는 `humanDescription.rootMotionBoneName`이다.
  - 그래서 엉덩이 이동이 포즈에 남았다. 한 주기(0.85초)에 엉덩이 로컬 Z가 0.07 → 2.28 m로 갔다가 0으로 돌아왔다.
  - 몸체가 움직인 것은 루트 모션이 아니라 Generic의 다른 값 때문이었다.
- **시험한 것**
  - 엉덩이를 Root node로 지정: 되돌아옴은 없어졌다. 하지만 이동이 클립마다 그 클립 엉덩이 방향 기준이라 Walk Forward는 40° 왼쪽, Run Right는 거의 앞으로 갔다. Rifle Run은 위쪽 성분도 생겼고, 모델이 0.9 m 파묻혔다.
  - Humanoid + 회전 기준 Body Orientation: 앞 −17°, 오른쪽 −70°.
  - Humanoid + 회전 기준 Original: 앞 1°, 왼쪽 5°, 오른쪽 −13°. 이것으로 정했다.
- **바뀐 것**
  - `MainCharacterSetup`
    - T-Pose와 모든 클립을 Humanoid로 바꿨다. 높이는 Feet 기준이다.
    - 마스크를 Humanoid 부위로 바꿨다(몸통·머리·팔·손; 루트·다리 제외).
    - Locomotion을 `Idle` 상태와 `Move` 트리로 나누고 `Moving` 불 매개변수를 더했다.
    - 트리 가운데에는 Rifle Idle의 처음 20프레임(Rifle Idle Anchor)을 둔다. 8.6초짜리 Idle을 가운데 두면 섞인 달리기가 약 9배 느려져 뒷걸음이 0.23 m/s였다.
    - 블렌드 위치는 Play 모드에서 클립 하나씩 잰 루트 모션 속도다(걷기 1.84, 달리기 4.13, 뒤·좌·우 4.61). `averageSpeed`(1.70, 3.09)는 틀렸다.
  - `PlayerBody`: `Moving`을 넣는다.
  - `RootMotionStride` + 새 `RootMotionAim`: 거리는 루트 모션, 방향은 의도한 속도에서 가져온다. 옆·뒤 걷기 클립이 없어 느린 옆걸음에 앞으로 걷기가 섞여(17%) 13~18° 비껴가던 것을 막는다.
- **테스트**: `PlayerMovementTests`에 `RootMotionAim` 테스트를 더했다. PWTA.Game.Tests 44개가 모두 통과했다.
- **검증**(Hillside House Mudflat Play, `Step`에 직접 명령)

  | 이동 | 요청 → 실제(m/s) | 방향 오차 | 발끝 높이 | 엉덩이 중심 이탈 |
  | --- | --- | --- | --- | --- |
  | 앞 | 2.9 → 2.5 | 0° | ≈0 m | 0.14 m 이하 |
  | 뒤 | 2.2 → 1.8 | 0° | ≈0 m | 0.14 m 이하 |
  | 오른쪽 | 2.9 → 3.2 | 0° | ≈0 m | 0.14 m 이하 |
  | 왼쪽 | 2.9 → 3.0 | 0° | ≈0 m | 0.14 m 이하 |
  | 달리기 | 5.9 → 5.4 | 0° | ≈0 m | 0.14 m 이하 |

  - 4초 서 있기: 이동 0.000 m.
  - 장전 트리거 → Actions가 `Reload` 상태로 바뀌었다.
  - 사격 트리거는 상태가 바뀌는 것까지만 확인했다(0.27초 클립이 끝나 `Empty`로 돌아와 있었다).
  - 총을 든 자세가 Humanoid 리타깃 뒤에도 자연스러운지는 눈으로 확인하지 않았다.

## 2026-12-04: 루트 모션으로 플레이어 이동

- **목적**: 캐릭터 모델 Animator의 Apply Root Motion을 켜고, 걷기·달리기 클립의 루트 모션이 몸체를 옮기게 한다.
- **그냥 켜면 생기던 문제**
  - `PlayerBody`와 `MainCharacterSetup`이 `applyRootMotion = false`로 강제했다.
  - 켜도 자식 모델만 앞으로 가고 Player 루트는 제자리였다. 그리드 검사도 없었다.
  - 블렌드 트리 입력이 실제 속도라서 멈춘 몸은 출발하지 못했다.
- **새 클래스**(`Runtime/Player/`)
  - `IGroundTraveler`, `IStride`, `ScriptedStride`(`Strides.cs`)
  - `RootMotionStride`: `OnAnimatorMove`에서 `deltaPosition` XZ를 넘긴다.
  - `PlayerMovement`: 이동량 적용, heading, 반동, 실제 속도. 반동과 이동 적용은 `Player`에서 옮겨 왔다. 설명 주석을 더해 `Player`는 아직 305줄이다.
- **바뀐 것**
  - `PlayerBody.Animate(intendedVelocity, heading, dt)`: 의도한 속도로 블렌드한다. `Build(traveler)`가 `Stride`를 고르고, 강제로 끄던 코드는 지웠다. `Teleported()`는 리셋할 때 다리를 바로 멈춘다.
  - `RouteFollower`: `Advance(body, speed, turnRate, ref heading, dt)`를 `DirectionFrom`(방향)과 `Advance(body, distance)`(이동)로 나눴다. 루트 모션의 이동량 길이만큼 경로선을 따라간다.
  - `MainCharacterSetup`: Animator의 `applyRootMotion = true`. 제자리 클립(Idle, Fire, Reload, Death)은 XZ를 포즈에 굽는다. 셋업을 다시 돌려 클립 메타와 컨트롤러를 갱신했다. 프리팹은 이미 켜져 있었다.
- **테스트**: 새 `PlayerMovementTests` 2개. `PlayerPartsTests`의 경로 테스트는 새 `Advance`로 바꿨다. PWTA.Game.Tests 43개가 모두 통과했다.
- **검증**(Hillside House Mudflat Play)
  - `Stride`가 `RootMotionStride`로 잡혔다.
  - 8 m 경로 → 0.14 m 안에 도착했다.
  - 걷는 동안 모델 로컬 위치가 (0,0,0)으로 유지됐다.
  - 걷기 요청 2.8 m/s에서 실제 속도가 약 2.8 m/s였다.
  - 대기 중 미끄러짐은 측정하지 못했다. 그때 키보드로 캐릭터를 움직이는 중이었다.

## 2026-12-04: 장전 중 조준선 감춤과 원형 쿨타이머

- **새 `GunSights`**(`Runtime/Player/`): 총 상태를 캐릭터 주변에 보여 준다. `Player`가 붙이고 매 프레임 `Refresh(GunSightState)`를 부른다.
  - 조준선: `PlayerDebugTools`에서 옮겼다. 게임 화면 요소라 맵 테스트 도구에 둘 이유가 없다. 모양과 색은 같다.
  - 장전 중에는 조준선을 감춘다.
  - 원형 쿨타이머: 장전 중 발밑 지면(네비게이션 그리드 높이 + 0.12 m)에 반경 0.85 m 고리를 그린다. 흐린 흰 바탕 고리 위로 노란 호가 화면 위쪽(카메라 방향)에서 시작해 시계 방향으로 차고(`Gun.ReloadProgress`), 다 차면 사라지고 조준선이 돌아온다.
  - 선 오브젝트는 플레이어의 자식이다(월드 좌표로 그림). Edit Mode에서는 `[ExecuteAlways]`가 없는 컴포넌트의 `OnDestroy`가 불리지 않아, 자식이 아니면 테스트마다 선이 남았다.
- **테스트**: 새 `GunSightsTests` 2개(장전 중 조준선 감춤과 링 채움, 링 시작 방향·높이·진행 방향). 전체 101개 통과(MapCaptureTests 제외).
- **검증**(Hillside Play): 장전 전 조준선 보임 → 장전 시작 시 조준선 감춤·링 표시 → 절반(0.51)에 48칸 중 26점 → 완료 후 탄 30발, 조준선 다시 보임·링 사라짐. 걷기·경로·조준은 그대로였다.

## 2026-12-04: 커서 쪽으로 넓어지는 시야, 화면 한계와 앞보기 기울기

- **목적**: 시야가 좁다. 커서가 가는 쪽을 더 보이게 하되 캐릭터는 화면 가운데에 두고, 더 당기면 앞을 보게 한다.
- **새 `CameraFraming`**(`Runtime/Player/`, `GameCamera`의 직렬화 설정, 상태 없는 계산)
  - 커서 쪽 확장: 커서가 화면 중심에서 15%를 넘으면 시점 중심이 땅 위에서 커서 쪽으로 미끄러진다. 초당 4로 따라간다. 오른쪽 드래그 중과 창이 포커스를 잃었을 때는 그대로 둔다.
  - 화면 한계: 커서가 가장자리까지의 70%(`limitPull`)에 오면 캐릭터(몸 중간)가 화면 가장자리에서 1/3 안쪽 경계(가운데 1/3)에 닿는다(`SlideToLimit`, 이분 탐색). 방향마다 경계까지의 거리를 찾아 밀므로 어느 방향이든 같다. 미는 거리는 카메라 거리의 60%(`maxSlide`)까지다. 경계가 그보다 멀면(낮은 각도에서 아래쪽 커서) 캐릭터는 안쪽에 머문다. 따라가는 중에도 매 프레임 경계를 지킨다.
  - 앞보기 기울기: 커서가 70%를 넘으면(`Overflow`) 넘친 만큼 카메라가 궤도 각도에서 10°로 서서히(초당 1.5) 낮아진다. 방향과 상관없고, 탑다운(예: 70°)에서도 같다. 커서 위치로만 정해져 기울기와 되먹임하지 않는다.
    - 처음에는 "캐릭터가 경계를 넘을 만큼 밀었는가"로 재고 위쪽만 끝까지 낮췄다. 아래쪽은 시점을 끝까지 밀어도 경계에 닿지 않아 낮아지지 않았다. 방향과 상관없이 낮추도록 커서 기준으로 바꿨다.
    - 좌우로 돌리지는 않는다. 조준이 커서의 화면 위치로 정해지므로 카메라가 돌면 조준도 따라 더 옆으로 밀린다(사용자와 정한 방식).
  - 근접 시점: 10 m보다 가까우면 최대 14° 낮춘다(6° 아래로는 안 내림). 앞으로 2 m 이끌지만 화면 한계 안에서만이라, 3 m에서는 거의 남지 않는다.
- **`GameCamera`**
  - 입력을 `CameraControls`로 읽어 `Step(controls, dt)`로 움직인다. 테스트가 장치 없이 부른다. `Attach(target, yaw, ground)`로 아무 카메라에나 붙인다.
  - 월드 지형 위 0.6 m 아래로 내려가지 않고, 올려도 같은 곳을 본다.
  - `Ahead`(앞보기 정도 0..1)와 `ViewPitch`(보이는 각도)를 읽을 수 있다.
- **테스트**: 새 `GameCameraTests` 5개(커서 당김·한계까지 밀기·넘침, 근접 각도 한계, 방향별 경계까지 밀기와 상한, 매 프레임 캐릭터가 가운데 1/3에 있는지와 위·옆·아래 기울기, 지형 위 유지). 전체 101개 통과(MapCaptureTests 제외).
- **검증**(Hillside Play, 640×360 렌더, 기본 거리 11 m, 커서를 끝까지)

  | 커서 | 캐릭터 화면 위치 | 앞보기 | 각도 |
  | --- | --- | --- | --- |
  | 중앙 | (0.50, 0.46) | 0 | 24° |
  | 위 | (0.50, 0.33) | 1 | 10° |
  | 오른쪽 | (0.33, 0.46) | 1 | 10° |
  | 아래 | (0.50, 0.53) | 1 | 10° |
  | 왼쪽 아래 | (0.64, 0.51) | 1 | 10° |

  - 탑다운 70°에서 위쪽 끝: 캐릭터 (0.45, 0.33), 각도 10.6°(방향 가중치를 없애기 전 측정).
  - 걷기, 경로, 조준, 포탑은 그대로였다. 에러 없음. 씬은 바뀌지 않았다.

## 2026-12-04: 정적 상태 제거와 큰 클래스 나누기

- **목적**: `CLAUDE.md` 객체지향 지침 6번(전역 상태 없음)과 1번(책임 하나, 300줄)을 Map Tool에 적용한다.
- **정적 가변 상태 제거**
  - `FoliageShockwave`(정적 클래스)를 지우고 인스턴스 클래스 `FoliageShockwaves`를 만들었다. `FoliageInteraction`도 인스턴스가 되었다. 둘 다 시계(`Func<float>`)를 받아 테스트에서 시간을 정할 수 있다.
  - 새 `FoliageEffects` 컴포넌트가 씬마다 두 효과를 갖고, 활성 씬의 것만 셰이더 전역값을 올린다. `FoliageEffects.For(scene)`가 찾거나 숨은 오브젝트(저장 안 함)로 만든다.
    - `FoliageInteractor`는 켜질 때 자기 씬의 효과에 등록한다. 게임의 `EffectManager`·`PlayerDebugTools`는 월드 씬의 효과로 충격파를 보낸다.
  - `MapNavigation`의 정적 `PreloadProfiles`·`ClearPreloadProfiles`를 없앴다. 인스펙터 `preloadProfiles`와 `Prepare(names)`만 남는다.
  - `MapNavDebug`의 정적 스크래치 리스트를 없앴다. 움직이는 물체 확인은 새 `MapObjectIndex.HasActorInRadius`로 한다.
  - 네비게이션 오버레이: 정적 메시·머티리얼·캐시·이벤트를 가진 클래스를 셋으로 나눴다.
    - `MapNavDebugSettings`: EditorPrefs 읽기·쓰기만 한다(메모리 상태 없음).
    - `MapNavDebugDrawer`: 한 Scene 뷰를 그리는 인스턴스. 메시, 머티리얼, 마우스 아래 칸을 갖는다.
    - `MapNavDebugOverlay`: Scene 뷰마다 하나. 자기 drawer를 만들고 닫힐 때 정리한다.
    - Workspace의 격자 토글은 이벤트 대신 0.5초마다 설정을 다시 읽는다.
  - `MapFoliageTreeRootEditor`의 정적 접기 상태는 `SessionState`로 옮겼다.
- **큰 클래스 나누기**(공개 API는 그대로)
  - `MapCapture`(840줄, 모드 문자열로 `switch`) → 모드별 클래스 7개와 `CaptureCamera`·`CaptureFrame`·`CaptureShading`(`Editor/Capture/`). `MapCapture`는 92줄.
  - `MapNavigationGrid`(817줄) → 데이터·뷰 캐시·질의 창구 409줄. 일은 `MapNavTerrain`·`MapNavViewBuilder`·`MapNavAreaLabeler`·`MapNavRouter`(`Runtime/Navigation/`)가 한다.
  - `MapObjectIndex`(696줄) → 549줄. 움직이는 물체는 `MapActorRegistry`로 옮겼다.
  - 한 파일에 있던 형식을 나눴다: `MapNavProfile`·`MapNavView`(`MapNavOccupancy.cs`에서), `MapGroundSettings`(`MapGroundSurface.cs`에서). MonoBehaviour와 에셋 형식은 원래 파일에 남아 GUID가 그대로다.
- **테스트**: 새 `FoliageEffectsTests` 3개(충격파 만료와 교체, 두 효과가 상태를 나누지 않음, 인터랙터가 자기 씬 효과에 등록). Game과 MapTool Edit Mode 테스트 94개가 모두 통과했다(MapCaptureTests 제외).
- **검증**
  - 캡처 7종(256 px, Hillside)의 PNG 해시가 나누기 전과 같다. 범례·지표도 같고, 시간 값(`viewBuildMs`)만 다르다.
  - Hillside Play: 걷기 2.91 m, 경로 도착, 조준, H·L·G 전환, 몬스터 8, 포탑 처치, 처치 드롭과 자석 획득, 충격파(3→4), 밀림(인터랙터 1 등록, 활성 1)이 그대로였다. 에러 없음. 씬은 바뀌지 않았다.
  - Scene 뷰 오버레이가 자기 drawer로 격자 메시(25,921칸)를 만든다.
- **남긴 것**
  - 300줄이 넘는 에디터 정적 도구(`MapPipelineCommands.Generation` 610, `MapFoliageTerrainBake` 542, `MapFoliageAuthoring` 425, `MapObjectCollector` 377, `MapNavigationAuthoring` 373, `MapAtmosphere` 372, `MapResourceManagerWindow` 369, `MapPipelineCommands` 363, `MapNavFootprintFit` 325, `MapFoliageTreeRootEditor` 329, `MapGround` 317)와 `MapRoad` 466: 한 기능의 단계가 모인 것이라 이번에는 나누지 않았다.
  - `MapObjectIndex`의 버킷 색인은 직렬화 필드라 옮기면 구운 에셋을 다시 구워야 해서 남겼다.
  - `MapNavDebugSettings`는 정적이지만 EditorPrefs만 읽고 쓴다.

## 2026-12-03: HUD에서 지형 읽기 분리

- **목적**: `CLAUDE.md` 객체지향 지침을 어긴 곳 중 5번. `GameHud`가 패널을 그리면서 지형의 경사, 알파맵 레이어, 길까지 직접 읽었다.
- **새 `GroundProbe`**(`Runtime/Core/GroundProbe.cs`)
  - `new GroundProbe(terrain, roads)` 또는 `GroundProbe.ForMap(map)`(지형 없으면 null)로 만든다.
  - `Sample(point)`가 `GroundSample`(`Slope`, `Surface`, `SurfaceWeight`, `Road`)을 돌려준다. `ToString()`이 HUD 한 줄이다.
- `GameHud`는 플레이어가 선 맵이 바뀔 때만 프로브를 다시 만들고, 샘플을 보여 주기만 한다.
- **테스트**: 새 `GroundProbeTests` 2개. 메모리에 만든 지형(서쪽 평지·풀, 동쪽 경사·흙)에서 확인한다. Game과 MapTool Edit Mode 테스트 91개가 모두 통과했다(MapCaptureTests 제외).
- **검증**(Hillside Play)
  - 시작 지점에서 "Ground slope 1.2°, Black Mud 99%"
  - 걷기 2.91 m, 경로 도착, 조준, H·L·G 전환 모두 그대로였다.
  - 에러 없음. 씬은 바뀌지 않았다.

## 2026-12-03: 총알·아이템·효과가 스스로 움직임, 캡슐화

- **목적**: `CLAUDE.md` 객체지향 지침을 어긴 곳 중 2번(관리자가 데이터 묶음을 대신 움직임)과 4번(public 가변 필드)을 고친다.
- **객체가 자기 행동을 갖는다**
  - `Item`(`Runtime/Items/`)
    - 움직임 셋(던져짐, 휴식, 끌려감)과 획득이 상태 객체다. 예전 `switch (item.state)`는 없어졌다.
    - `Tick(dt)`이 `Stays`·`Collected`·`Expired`를 돌려준다. 깜박임과 수명도 아이템이 맡는다.
    - `ItemManager`는 드롭, 모양별 풀, 종류별 머티리얼, 세기, `ItemCollected` 이벤트만 맡는다.
  - `Bullet`(`Runtime/Projectiles/`)
    - 스스로 날고 레이캐스트로 맞힘·관통·멈춤을 정한다(`Fly`). 트레일이 사라지는 시점도 안다(`Retire`, `HasFaded`).
    - 맞힘과 빗나감은 `ProjectileManager.Damaged`·`Missed`에 알린다. 관리자는 발사, 풀, 세기, `Hit` 이벤트, 놀람과 착탄 충격파만 맡는다.
    - 정적 레이캐스트 버퍼(`stepHits`, `byDistance`)는 관리자 인스턴스 필드가 되었다.
  - `IEffect`, `Debris`, `Flash`(`Runtime/Effects/`): 조각과 불꽃이 자기 `Tick`을 갖는다. `EffectManager`는 만들고 끝난 것을 지운다.
- **캡슐화**(직렬화 이름은 그대로라 에셋·프리팹·씬 값이 바뀌지 않았다)
  - 정의 에셋: `GunDefinition`, `ProjectileDefinition`, `ItemDefinition`, `MonsterDefinition`의 필드를 `[SerializeField] private`로 바꾸고 대문자 읽기 프로퍼티를 두었다. 테스트와 에디터만 쓰는 `internal set`과 `SetDrops`를 두었다(`Runtime/AssemblyInfo.cs`가 `PWTA.Game.Editor`, `PWTA.Game.Tests`에 연다).
  - `FoliageShock`: private 필드와 생성자의 값. 오프셋은 `WithOffset`으로 바꾼다.
  - `DamageInfo`: `readonly struct`, 생성자로 만든다(`new DamageInfo(amount, team, direction, point, sourcePosition, source)`).
  - `GameWorld`: `monsterSettings`, `itemSettings`, `effectSettings`, `spawnMonstersOnStart`를 private으로 하고 `MonsterSettings`, `ItemSettings`, `EffectSettings`, `SpawnsMonstersOnStart`로 읽는다. 각 설정 클래스도 필드가 private이다. 몬스터를 낼 월드는 `GameWorld.Create(…, spawnMonsters: true)`로 만든다.
  - `ItemCollector`: 주인·오프셋·반경은 만들 때 정해지고 바뀌지 않는다. 획득 수는 `ItemManager`가 고치지 않고 수집기가 센다(`Took`).
  - `Turret`(사거리, 회전 속도, 각도 제한, 조준 허용, 대기 회전), `PlayerBody`(`characterPrefab`, 밀어내기), `GameCamera`(대상, 각도, 거리, 감도): private 직렬화 필드와 읽기 프로퍼티. `map_add_play_tester`는 캐릭터 모델을 `SerializedObject`로 넣는다.
- **테스트**: 정의 값은 `internal set`으로, 자석 반경은 수집기를 다시 만들어 바꾼다. Game과 MapTool Edit Mode 테스트 89개가 모두 통과했다(MapCaptureTests 제외).
- **검증**
  - 에셋 값이 그대로다: Rifle 500 rpm·탄창 30·2.2초·4 kg, Turret MG 200 rpm·15 kg, Heavy Bullet 데미지 2·60 m/s, Test Shape 체력 4·드롭 3종 2~4개, Game World 8마리·10~30 m·3초, House Turret 50 m.
  - Hillside Play: 1초 걸어 2.91 m, 12 m 경로 124프레임에 도착, 조준 대상 잠금, H·L·G 전환, 적대 대상 8개, House Turret 20발에 3처치.
  - 플레이어 2.5 m 앞에서 몬스터를 죽이면 조각 10개와 아이템이 떨어졌고, 5초 안에 자석으로 2개를 주웠다(수집기 값 6).
  - 에러 없음. Hillside 씬은 바뀌지 않았다.

## 2026-12-03: Player 분리, 대상과 처치를 계약으로

- **목적**: `CLAUDE.md` 객체지향 지침을 어긴 곳 중 1번(Player가 여러 책임)과 3번(`Monster` 구체 클래스 의존)을 고친다.
- **Player 분리**(522줄 → 290줄)
  - 새 일반 클래스
    - `GridMotor`: 그리드 이동, 높이 맞추기, 열린 칸 찾기, 맵·프로필 찾기
    - `RouteFollower`: 경로 계획·따라가기·다시 계획, 거절 지점
    - `PlayerAim`: 커서가 가리키는 것
    - `StatusLine`: 상태 메시지
  - 새 인터페이스 `IPlayerCommandHandler`. `GameHud`(H), `PlayerBody`(L), `PlayerDebugTools`(G, Shift+G, F)가 자기 명령을 처리한다. 예전에는 `Player.Step`이 이들의 필드를 직접 바꿨다.
  - 같은 김에 캡슐화했다. `GameHud.showHud`, `PlayerBody.lightsOn`, `PlayerDebugTools`의 설정은 `[SerializeField] private`가 되었고 읽기 프로퍼티(`Visible`, `LightsOn`, `ShowGrid`, `GridMode`)를 둔다. 직렬화 이름은 같아 프리팹 값이 그대로다.
  - 자석은 월드에 들어갈 때 가운데와 반경을 한 번에 넘긴다. 예전에는 `Player`가 `ItemCollector` 필드를 고쳤다.
  - API: `Player.Route`(`RouteFollower`), `Aim`, `Status`, `Motor`로 바뀌었다. `Map`, `Grid`, `Profile`, `HasAim`, `AimPoint`, `AimTarget`, `HasDestination`, `RouteIndex`, `Destination`, `RemainingDistance`, `TryGetRejectedPoint`, `HasStatus`는 지웠다(부품에서 읽는다).
- **대상과 처치 계약**
  - `ITarget : IDamageable`(`Body`, `Velocity`, `Health`, `MaxHealth`), `ITargetSource`, `IKillCredit`, `Targets` 도우미
  - `Monster`가 `ITarget`, `MonsterManager`가 `ITargetSource`를 구현한다.
  - `GameWorld.CollectTargets(team, list)`, `GameWorld.ReportKill(victim, killer)`, `GameWorld.Killed` 이벤트
  - `Turret.Target`은 `ITarget`이다. 대상은 월드에서 받고, 처치 수는 월드가 알려 준다(`IKillCredit`). `TurretManager`는 몬스터 이벤트를 구독하지 않는다.
  - 플레이어 조준 대상(`Aim.Target`)은 적대 `ITarget`이다.
- **테스트**: 새 `PlayerPartsTests` 4개(조준, 대상 모으기, 처치 알림, 경로 따라가기). Game과 MapTool Edit Mode 테스트 89개가 모두 통과했다(MapCaptureTests 제외).
- **검증**(Hillside Play)
  - 1초 걸어 2.91 m. 12 m 경로는 124프레임에 도착했고 남은 거리 0, 상태 "Arrived.".
  - 위에서 몬스터를 가리키면 조준 대상이 그 몬스터다.
  - H, L, G 명령이 각 컴포넌트에서 뒤집혔다.
  - 적대 대상 8개(살아 있는 몬스터 8마리). House Turret은 대상을 쫓아 11발에 1처치.
  - 에러 없음

## 2026-12-03: 플레이어에서 차량 제거, 객체지향 설계 지침

- **목적**: `Player`와 `PlayerBody`가 `BodyKind`(Character/Vehicle)로 이동, 모양, 총구, 반동, 자석, 경로 따라가기를 분기했다. 캐릭터는 캐릭터만 맡게 하고, 이런 종류별 분기를 막는 설계 지침을 둔다.
- **뺀 것**
  - `Player.BodyKind`, `Body`, `SetBody`, Tab 전환
  - 차량 이동(`DriveVehicle`, `FollowRouteVehicle`)과 기울기
  - 차량 설정(속도, 후진, 가속, 조향, 축거, 자석 5 m)
  - `PlayerBody`의 차량 모양·바퀴·전조등, `Roll`, 바퀴자국(`StampTracks`, `leaveTireTracks`)
  - 입력의 `switchBody`·`brake`
  - `map_add_play_tester`의 `body` 인수, Workspace의 몸체 선택
- **이름 바꿈**(값은 `FormerlySerializedAs`로 이어짐)
  - `characterMagnetRadius` → `magnetRadius`
  - `characterPushRadius`/`Strength` → `pushRadius`/`Strength`
  - `Player.Step`의 `DriveCharacter` → `Walk`. `Player.ProfileName` = "Character".
- **맵 도구에 남은 것**: Vehicle 네비게이션 프로필과 `MapGroundSurface.StampSegment`(바퀴자국)는 맵 데이터·API라 그대로 두었다. 지금은 Play에서 부르는 곳이 없다.
- **프리팹 경로**
  - 사용자가 Player.prefab을 `Assets/Characters/Prefab/PlayerCharacter.prefab`으로, MainCharacter.prefab을 `Character.prefab`으로 옮겼다.
  - 코드(`MapPlayTestAuthoring.PlayerPrefabPath`·`GameWorldPrefabPath`, `MainCharacterSetup.PrefabPath`)는 이제 고정 경로 대신 GUID로 찾는다.
  - PlayerCharacter.prefab은 다시 직렬화해 옛 차량 필드를 지웠다.
- **지침**: 저장소 루트 `CLAUDE.md`에 객체지향 설계 규칙을 두었다(책임 하나, 종류 분기 대신 다형성, 캡슐화, 객체가 자기 행동을 가짐, 추상 의존, 전역 상태 없음, 정의/런타임 분리, 합성, 테스트 가능성).
- **검증**
  - Game과 MapTool Edit Mode 테스트 85개가 모두 통과했다(MapCaptureTests 제외).
  - Hillside Play: 1초 걸어 2.91 m 이동(애니메이션 속도 2.94), 사격 성공(29/30), 자석 3.5 m, 프로필 Character. 에러 없음.

## 2026-12-03: 애니메이션 레이어(로코모션·액션)와 탄창

- **목적**: 캐릭터 애니메이션을 Animator가 맡게 한다. 이동은 블렌드 트리 로코모션으로, 사격·장전은 별도 레이어로 나눈다. 장전 애니메이션을 쓰려고 총에 탄창을 넣는다.
- **결정**: 탄창은 총 에셋 설정이다(0이면 무한). R은 장전, 시작 위치 리셋은 Backspace로 옮긴다.
- **Animator**(`MainCharacterSetup`이 다시 만든다)
  - 레이어 `Locomotion`: 2D 블렌드 트리 하나(`MoveX`, `MoveZ`, `MoveScale`). 예전 기본 레이어와 같다.
  - 레이어 `Actions`(예전 Upper Body): 척추 위 마스크, Override, 가중치 1 고정.
    - 상태 `Empty`(기본, 모션 없음), `Fire`, `Reload`
    - Any State에서 `Reload`·`Fire` 트리거로 들어가고, 클립이 끝나면 `Empty`로 돌아간다.
    - `ReloadSpeed`가 장전 클립(3.3초)을 총의 장전 시간에 맞춘다.
  - 예전에는 코드가 쏜 뒤 0.35초 동안 상체 레이어 가중치를 직접 올렸다. 이제 코드는 매개변수만 넣는다(`PlayerBody.Fired`, `PlayerBody.Reloading`).
  - 모든 상태의 Write Defaults를 껐다. 그래서 `Empty`는 아무것도 쓰지 않고 Locomotion이 그대로 보인다.
  - 컨트롤러 에셋을 지우고 새로 만들면 GUID가 바뀌어 프리팹의 Animator 연결이 끊겼다. 이제 에셋을 비우고 다시 채운다.
- **탄창**
  - `GunDefinition`: `magazineSize`, `reloadSeconds`, `UsesMagazine`
  - `Gun`: `Ammo`, `Reloading`, `ReloadProgress`, `StartReload`, `ReloadStarted`·`ReloadFinished` 이벤트
  - 마지막 발에서 자동 장전, 장전 중 사격 불가. Rifle은 30발·2.2초, Turret MG는 탄창 없음(예전과 같음).
  - 입력: `PlayerCommands.reload`(R), `reset`은 Backspace. HUD 총 줄에 남은 탄이나 장전 진행률을 보인다.
- **테스트**: `GunTests`에 탄창 테스트 2개. Game과 MapTool Edit Mode 테스트 85개가 모두 통과했다(MapCaptureTests 제외).
- **검증**(Hillside Play, Animator를 직접 갱신하며 확인)
  - 레이어 Locomotion·Actions 모두 가중치 1
  - `Empty`일 때 척추 회전이 Actions를 끈 것과 같다(차이 0°).
  - 한 발: 29/30, Actions가 `Fire`로 간다. 척추가 로코모션과 14.9° 다르다. 0.7초 뒤 `Empty`.
  - 장전: `Reload` 상태, 속도 1.5. 장전 중 사격은 거부된다. 2.4초 뒤 `Empty`.
  - 런타임 예외 없음

## 2026-12-03: 게임 프레임워크(GameWorld와 관리자)

- **목적**: 플레이 기능이 플레이 테스터 두 클래스(`MapPlayTester` 약 1050줄, `MapPlayTesterCombat` 약 500줄)에 몰려 있었다. 객체 종류마다 관리자를 두는 구조로 바꿔 게임을 계속 키울 수 있게 한다. 설계는 [game-framework.md](game-framework.md).
- **결정**: 씬마다 하나인 `GameWorld`가 관리자를 가진다(정적 싱글턴 없음). 새 어셈블리 `PWTA.Game`. 이번 단계는 틀을 만들고 기존 기능을 동작 그대로 옮긴다.
- **어셈블리와 이동**
  - `PWTA.Game`, `PWTA.Game.Editor`, `PWTA.Game.Tests`를 만들었다. `PWTA.MapTool.Editor`가 `PWTA.Game`을 참조한다.
  - 스크립트는 `.meta`와 함께 옮겨 GUID를 지켰다. 그래서 Player.prefab, House Turret, 총·탄·아이템 에셋의 스크립트 연결이 그대로다.
    - 이름이 바뀐 것: `MapPlayTester` → `Player`, `MapTestEnemy` → `Monster`, `MapTestTurret` → `Turret`, `MapPlayTesterCamera` → `GameCamera`
    - 그대로 옮긴 것: `Gun`, `GunDefinition`, `ProjectileDefinition`, `ItemDefinition`, `IGunHolder`, `MainCharacterSetup`(Game.Editor)
    - 테스트: `GunTests`, `ItemTests`, `MapTestTurretTests` → `TurretTests`, `MapPlayTesterCombatTests` → `MonsterTests`
  - 지운 것: `MapPlayTesterCombat`, `MapPickupItems`. 코드는 관리자로 나눴다.
- **새 구조**
  - 핵심: `GameWorld`, `GameManager`, `WorldGround`(그리드 → 지형 → 평지), `GameEntity`, `Team`, `IDamageable`, `DamageInfo`
  - 관리자(틱 순서): Character → Projectile → Monster → Turret → Item → Effect. 총알이 몬스터보다 먼저 움직이는 것은 예전 순서와 같다.
  - 총알은 "적인가"가 아니라 다른 팀의 `IDamageable`을 맞힌다. 같은 팀은 지나간다. 포탑은 플레이어 편이다.
  - 드롭 목록이 플레이어에서 몬스터 종류(`MonsterDefinition`)로 옮겨 갔다.
  - 수집기(`ItemCollector`)는 여럿일 수 있다. 아이템은 가장 가까운 수집기로 간다.
  - 플레이어를 나눴다: `Player`(이동·경로·조준·총), `PlayerInput`(장치 → `PlayerCommands`, `Player.Step`), `PlayerBody`(모양·애니메이션·조명·바퀴 자국), `GameHud`, `PlayerDebugTools`(경로·조준선·G 오버레이·충격파), `GameCamera.Follow`.
  - Animator 매개변수 상수는 `PlayerBody`로 옮겼다.
- **에셋과 씬**
  - 새 에셋: `Assets/Map Resources/Monsters/Test Shape.asset`(Coin·Gem·Capsule Cell, 2~4개, 체력 4), `Assets/Map Resources/Game World.prefab`(Test Shape 8마리).
  - Player.prefab: `PlayerBody`(MainCharacter), `GameHud`, `PlayerDebugTools`를 붙였다. 예전 필드(적 수·체력·드롭·처치당 개수)는 Game World와 Test Shape로 옮겨 갔다.
  - Hillside: 사용자 확인 뒤 저장했고, Game World 인스턴스를 넣어 다시 저장했다.
  - `map_add_play_tester`가 씬에 Game World가 없으면 넣는다(`MapPlayTestAuthoring.EnsureGameWorld`).
- **테스트**
  - 게임 테스트 어셈블리에 `GameTestSceneSetup`을 두었다. 빠져 있을 때는 빈 씬을 여는 테스트가 모두 "untitled scene unsaved"로 실패했다.
  - 새 `GameWorldTests` 6개: 관리자 순서와 `Get<T>`, 종료 정리, 같은 팀 통과, 몬스터 종류별 드롭, 수집기별 자석, 포탑 처치 기록.
  - `MapPlayTesterTests`는 Game World 배치와 플레이어 부품도 확인한다.
  - 결과: Game과 MapTool Edit Mode 테스트 83개가 모두 통과했다(MapCaptureTests 제외).
- **검증**(Hillside Play)
  - 월드 1개, 관리자 순서, 그리드·지형 땅. Test Shape 8마리.
  - 플레이어: 월드 참가, 자석 3.5 m, 모델 Animator.
  - 사격: 4발에 처치. 아이템 3개가 떨어졌고, 다가가자 자석으로 모였다(Coin 4, Gem 1). 충격파 시작점은 총구와 같다(Rifle 오프셋 0).
  - House Turret: 처치 1을 기록했다.
  - 경로 이동: `MoveZ` 2.94.
  - 런타임 예외는 없었다.

## 2026-12-03: 플레이어 프리팹

- **목적**: 플레이어(플레이 테스터)의 설정을 맵마다 다시 넣지 않고 한 곳에서 관리한다.
- **바뀐 것**
  - Hillside의 플레이 테스터를 `Assets/Map Resources/Player.prefab`으로 저장하고, 씬 오브젝트를 그 인스턴스로 연결했다.
    - 프리팹 루트는 원점·활성 상태로 저장했다. 씬 인스턴스는 제자리(37.33, 3.97, 59.75)에 있다.
    - 담긴 설정: Character 몸체, 총 Rifle, MainCharacter, 아이템 3종, 처치당 2~4개, 적 8마리.
  - `map_add_play_tester`는 새 테스터를 이 프리팹의 인스턴스로 놓는다. `MapPlayTestAuthoring.PlayerPrefabPath`.
- **씬**: Hillside는 저장하지 않았다(저장 안 된 다른 변경이 있었다). 인스턴스 연결은 씬을 저장해야 남는다.
- **검증**
  - 에디터: 씬 오브젝트가 Player.prefab에 연결됐다(Connected).
  - Play: 모델 Animator, Rifle, 적 8마리, 아이템 3종, 자석 3.5 m가 그대로였다.

## 2026-12-03: MainCharacter 프리팹이 플레이 캐릭터를 대신함

- **목적**: 플레이 테스터의 캡슐 캐릭터를 MainCharacter.prefab(Mixamo 모델)로 바꾸고, 움직임과 사격에 맞춰 애니메이션한다.
- **결정**: 이동·사격·아이템·차량 전환은 `MapPlayTester`가 계속 하고, 프리팹은 캐릭터 몸체가 된다. 프리팹의 BotD `PlayerCharacter`는 그대로 둔다.
- **바뀐 것**
  - `MapPlayTester.characterPrefab`가 새로 생겼다. 비우면 캡슐을 쓴다. 기존 필드는 그대로다.
    - 모델의 Animator를 몸체의 지면 속도(`MoveX`/`MoveZ`/`MoveScale`)와 사격(`Fire`, Upper Body 가중치)으로 움직인다.
    - 모델이 있으면 총구가 1.4 m 높이, 0.7 m 앞이다.
  - `MainCharacterSetup`(에디터, 메뉴 Planting Day/Set Up Main Character Animation)이 다음을 만든다.
    - T-Pose.fbx: Generic 아바타, 루트 `mixamorig:Hips`
    - 클립 9개: 아바타 복사, 이동 클립 반복, 엉덩이 이동을 루트 모션으로
    - 상체 마스크와 컨트롤러
    - 프리팹 T-Pose의 Animator
  - `map_add_play_tester`가 새 테스터에 MainCharacter 프리팹을 기본으로 넣는다.
- **에셋**
  - 새로 만든 것: `Assets/Characters/MainCharacter.controller`, `MainCharacter Upper Body.mask`.
  - 고친 것: 클립 FBX들과 T-Pose.fbx의 가져오기 설정, `MainCharacter.prefab`(Animator 추가).
- **씬**: Hillside 플레이 테스터의 `characterPrefab`을 지정했지만, 씬은 저장하지 않았다. 작업 당시 씬에 저장되지 않은 다른 변경(테스터 비활성화 등)이 있었다.
- **검증**: 모두 Hillside Play에서 했고, 꺼져 있던 테스터는 Play 동안만 켰다.
  - 정지: Rifle Idle.
  - 경로 이동: `MoveZ` 2.94(걷기 속도). 엉덩이가 몸체 위에 머물러(지역 XZ 0.0/0.21) 제자리 재생이 확인됐다.
  - 4초 연사: 34발. 상체 가중치 1, Fire 상태 399/403 프레임. 캡처에서 총알이 올린 손 바로 앞에서 나갔다.
  - 차량 전환과 복귀: 모델과 Animator를 다시 만든다.

## 2026-12-03: 적이 떨어뜨리는 아이템과 자석 획득

- **목적**: 적을 처치하면 보상이 눈에 보이게 한다. 처치하면 아이템이 주변으로 튀어 나오고, 플레이어가 가까이 가면 자석처럼 끌려와 획득된다.
- **구조**
  - `ItemDefinition`(ScriptableObject): 값, 드롭 가중치, 모양·크기·색·HDR emission, 땅에 남는 시간.
  - `MapPickupItems`: `MapPlayTesterCombat` 오브젝트에 붙어 그 `Tick`에서 돈다. `Drop`, `SetDrops`, `SetCollector`, `Collected`, `TotalValue`, `ItemCollected`.
  - `MapPlayTesterCombat`: `dropsPerKill`, `Items`, `HasGround`. `Die`가 아이템을 떨어뜨린다. `Additive`, `AddSpark`를 internal로 열었다.
  - `MapPlayTester`: `enemyDrops`, `dropsPerKill`, 캐릭터·차량 자석 반경. 몸체를 바꾸면 자석 반경과 끌어당기는 높이가 바뀐다. HUD 한 줄 추가.
- **결정**: 획득은 지금은 수만 센다(체력·탄약이 아직 없음). 종류는 에셋으로 여러 개. 차량도 줍는다.
- **에셋과 씬**: `Assets/Map Resources/Items/`에 Coin, Gem, Capsule Cell. Hillside의 플레이 테스터 `enemyDrops`에 세 종류를 넣고 저장했다.
- **검증**
  - `ItemTests` 6개(처치 시 개수와 퍼짐·착지, 드롭 끄기, 지연 뒤에만 자석·값 합계, 반경 밖은 그대로·한 번 잡히면 따라옴, 수명, 가중치)와 `GunTests` 7개, `MapTestTurretTests` 4개가 통과했다.
  - Hillside Play: 스크립트로 적 하나를 처치하자 3개가 떨어졌다. 하나는 3.5 m 안으로 튀어 바로 획득됐고, 둘은 땅 위 0.17~0.26 m에 멈췄다. 5 m 넘게 떨어진 아이템은 끌려오지 않았다. 아이템 1 m 옆에 서자 1초 안에 획득됐다(Coin, Capsule Cell, 값 합 12). 포탑의 처치도 아이템을 떨어뜨렸다. 30초 지난 아이템은 사라졌다. 차량으로 바꾸면 자석 반경이 5 m가 되는 것까지 확인했고, 차량으로 줍는 장면은 Play에서 보지 못했다(같은 코드 경로, 반경만 다름).

## 2026-12-03: 총 추상화

- **목적**: 플레이어·포탑·(앞으로) 적이 같은 총을 들게 한다. 전에는 탄속·데미지·총알 모양·쏘기 충격파가 `MapPlayTesterCombat`에 하나씩만 있었고, 연사 간격은 플레이 테스터와 포탑에 따로 있었다.
- **구조**
  - `ProjectileDefinition`(ScriptableObject): 데미지, 관통 수와 관통마다 남는 데미지 비율, 탄속, 사거리, 겉모습, 착탄 충격파, 놀람 반경.
  - `GunDefinition`(ScriptableObject): 탄, 분당 발사 수, 한 발마다의 충격파(`FoliageShock`), 반동(사수 밀림), 무게(이동·회전 속도 비율).
  - `IGunHolder`: 사수. `transform`과 `ApplyRecoil(push)`. `MapPlayTester`와 `MapTestTurret`이 구현한다.
  - `Gun`: 사수가 든 런타임 상태(쿨다운). `Tick`, `TryFire`.
  - 탄 퍼짐은 처음에 넣었다가 뺐다. 총알은 조준 방향 그대로 나간다.
- **바뀐 동작**
  - 총알이 관통한다. 적을 뚫을 때마다 데미지가 줄고, 지형·건물에서는 멈춘다. 사수 자신의 콜라이더는 건너뛴다.
  - 적 체력이 소수가 됐다(관통 뒤 줄어든 데미지).
  - 플레이어는 쏠 때마다 뒤로 밀리고(Rifle 한 발 약 3.5 cm), 총 무게만큼 느리게 걷고 돈다.
  - 쏘기 충격파 값은 이제 총 에셋에 있다. Rifle에는 플레이 테스터의 가운데 클릭 값(5, 2 m, 45 m/s)을 넣었다.
  - 쏘기 충격파는 사수 발밑(지면 + 0.5 m)이 아니라 총구 끝에서 시작한다. `FoliageShock.offset`으로 사격 방향 기준(x 오른쪽, y 위, z 총열 앞쪽) 시작점을 옮길 수 있다(기본 0).
  - 포탑: 총열 하한을 -10°에서 -35°로 넓혔고, 총열이 닿지 않는 각도의 적은 고르지 않는다. 4.2 m 받침대 위에서 비탈 아래 적을 겨누려면 -12°가 필요한데 하한에 걸려 한 발도 쏘지 못하던 문제를 고쳤다.
  - 제거한 필드: `MapPlayTesterCombat`의 `bulletSpeed`, `bulletRange`, `damage`, `startleRadius`, `impactShock`, 총알 겉모습, `fireShock*`; `MapPlayTester.fireInterval`; `MapTestTurret.fireInterval`.
- **에셋과 씬**: `Assets/Map Resources/Guns/`에 Rifle Bullet, Heavy Bullet, Rifle, Turret MG. Hillside의 플레이 테스터에 Rifle, House Turret에 Turret MG를 지정하고 포탑 각도 하한을 바꿔 저장했다.
- **검증**
  - `GunTests` 6개(연사 간격과 쌓이지 않는 쿨다운, 관통과 감쇠, 벽에서 멈춤, 사수 밀림, 무게 비율, 자기 콜라이더 통과와 처치 귀속)와 `MapTestTurretTests` 4개가 통과했다. 모두 맵 없는 빈 씬에서 돈다.
  - Hillside Play: 플레이어 3초 연사 26발(0.12초 간격). 포탑은 Turret MG로 3초에 9발. 한 발 쏜 뒤 플레이어가 조준 반대쪽으로 0.037 m 밀렸다.
  - `MapPlayTesterCombatTests`는 새 API로 고쳤지만, 평지 맵을 만들어 GPU 오류를 낸 적이 있어 돌리지 않았다.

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
