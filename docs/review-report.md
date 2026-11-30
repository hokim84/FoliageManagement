# Planting Day 맵 툴 리뷰 보고서

> 2026-11-30: 이 보고서가 다루는 `Assets/Scripts/FoliageEngine`(Grass Builder, Foliage Day 등)과 `Assets/Maps`의 `Black Mire`, `Hollow Acres`, `Rainy Dusk Homestead`는 삭제했다. 해당 코드와 맵을 가리키는 링크는 더 이상 열리지 않으며, 내용은 작성 시점(2026-11-27)의 기록이다.

작성일: 2026-11-27 · 대상: `Assets/Scripts/MapTool`, `Assets/Scripts/FoliageEngine`, `Assets/00_Graphics/TA/Shaders`, `Assets/Maps`, `Assets/Map Resources` · 기준선: 상용 툴(Gaia, MicroSplat, World Creator 등)

## 1. 요약

생성 결과물이 기대에 못 미치는 원인은 AI가 고르는 파라미터에 있지 않다. 생성기, 에셋, 피드백 구조에 있다.

1. **생성기가 최소 구현이다.** 지형은 단일 옥타브 Perlin과 평탄화 사각형 하나로 만든다. 표면은 0/1 하드 사각형으로 칠한다. 식생은 지터 그리드에 독립 확률로 채운다. 이 세 가지가 직선, 규칙 패턴, 각진 경계 같은 인공적인 특징을 만든다.
2. **에셋이 플레이스홀더다.** 건물과 프롭은 모두 기본 Cube를 조합해 만들었다. 풀은 삼각형 8개짜리 단색 메시다. 지면 텍스처는 128px 사인 패턴이다. 조명은 flat ambient이고 포스트프로세싱이 없다. 알고리즘이 좋아져도 화면 품질에는 상한이 걸린다.
3. **AI가 결과를 볼 수 없다.** MCP 명령 36개는 모두 저수준 좌표와 ID를 받는다. 이미지를 돌려주는 명령은 길찾기 마스크(`map_navigation_image`) 하나뿐이다. AI는 지형, 표면, 식생, 배치를 확인하지 못한 채 숫자를 추측한다.
4. **UI는 기능 노출 수준에 머문다.** 창마다 IMGUI, UXML, C# 빌드 UI가 섞여 있어 외형이 통일되지 않는다. Scene 뷰에서 직접 편집할 수 없어 피벗 위치와 숫자 입력에 의존한다. 진행률, 갱신 필요 상태, 영역 시각화가 없다.

반면 기반 설계는 건전하다. UI와 MCP가 같은 Authoring 계층을 호출하고, ID 기반 데이터와 저장·재개방 흐름이 갖춰져 있으며, 배치 판정(경사, 구멍, 겹침 SAT)과 A* 검증이 동작하고 테스트도 있다. 따라서 전면 재작성보다 **생성기 교체, 에셋 파이프라인 구축, 시각 피드백 추가**를 우선하는 것이 효율적이다.

### 우선순위 Top 10

| # | 개선 항목 | 영역 | 효과 | 규모 |
| --- | --- | --- | --- | --- |
| 1 | `map_capture`: 탑뷰·원근·레이어별 이미지 반환 | AI | AI가 결과를 보고 고치는 루프의 전제 조건 | 중 |
| 2 | 지형 생성기 교체: fBm·리지·도메인 워프·침식, 다중 지형 프리미티브 | 생성 | 지형 인상이 가장 크게 바뀜 | 중~대 |
| 3 | 규칙 기반 자동 스플랫(경사·높이·곡률·노이즈)과 소프트 페인팅 | 생성 | 사각형 경계 제거, 자연스러운 표면 전이 | 중 |
| 4 | 식생 샘플링을 Poisson으로 바꾸고 노이즈 밀도로 군집 생성, 경계 falloff | 생성 | 격자 패턴 제거, 군락과 빈터 표현 | 소~중 |
| 5 | 실제 에셋 파이프라인: Poly Haven → Terrain Layer·프리팹 자동 생성 | 에셋 | 품질 상한 해제 | 중 |
| 6 | 씬 분위기 기본값: 스카이박스, 그라디언트 ambient, 반사 프로브, Volume | 생성 | 즉시 체감되는 화면 품질 향상 | 소 |
| 7 | 식생 렌더링: 그림자, LOD·컬링, SealM2 셰이더 indirect 경로 수정 | 렌더링 | 입체감과 바람, 대량 렌더링 성능 | 중 |
| 8 | 의도 기반 고수준 MCP 명령과 트랜잭션·undo 명령 | AI | 프롬프트를 의도대로 반영, 왕복 횟수 감소 | 중~대 |
| 9 | Scene 뷰 직접 편집(EditorTool·Overlay)과 영역 시각화 | UI | 숫자 입력 위주 작업 탈피 | 중 |
| 10 | UI 디자인 시스템 통일, 단계형 워크스페이스, 인코딩·레거시 버그 수정 | UI | 외형 완성도와 신뢰성 | 중 |

---

## 2. 생성 결과물 품질

### 2.1 지형 높이

**현재 구현**: [MapTerrainAuthoring.cs:10-37](../Assets/Scripts/MapTool/Editor/MapTerrainAuthoring.cs#L10)

```csharp
var offset = new Vector2(random.Next(0, 4096), random.Next(0, 4096));                        // 정수 오프셋
float noise = Mathf.PerlinNoise(offset.x + uv.x * frequency, offset.y + uv.y * frequency);  // 단일 옥타브
float meters = baseHeight + (noise * 2 - 1) * amplitude;
meters = Mathf.Lerp(meters, region.heightMeters, weight);                                    // 절대 높이로 평탄화
```

| 문제 | 근거 | 결과 |
| --- | --- | --- |
| 단일 옥타브 Perlin이다. 옥타브, 리지, 도메인 워프, 침식이 없다. | 위 코드 | 한 가지 크기의 둥근 언덕만 생긴다. 주파수를 낮추면 밋밋하고 높이면 계란판처럼 된다. |
| 기본 기복이 작다. 기본값은 amplitude 4m, frequency 4이고, `PerlinNoise`는 주로 0.25~0.75 범위를 낸다. | [MapTerrainRoot.cs:24-36](../Assets/Scripts/MapTool/Runtime/MapTerrainRoot.cs#L24) | 높이 범위 48m 가운데 실제 기복은 약 ±2m다. |
| 정수 오프셋을 쓰고 기본 주파수가 4다. Perlin은 정수 격자점에서 항상 0.5를 낸다. | [MapTerrainAuthoring.cs:16](../Assets/Scripts/MapTool/Editor/MapTerrainAuthoring.cs#L16) | 32m 간격의 격자점이 모두 기준 높이에 고정된다. |
| 평탄화 영역이 하나뿐이다. 내부를 절대 높이로 완전히 평평하게 만든다. | [MapTerrainRoot.cs:15-22](../Assets/Scripts/MapTool/Runtime/MapTerrainRoot.cs#L15), [MapWorkspace.cs:173](../Assets/Scripts/MapTool/Editor/MapWorkspace.cs#L173) | 테이블이나 메사처럼 보인다. 스펙 예제 값으로 계산하면 경계 경사가 약 30°다. |
| 스펙의 "북쪽 산등성이, 중앙 분지" 같은 영역 프리미티브가 없다. | [map-tool-spec.md:46](./map-tool-spec.md) | 프롬프트의 지형 의도를 반영할 수단이 없다. Ashline 맵은 외부에서 만든 RAW에 의존했다. |
| 조각, 부드럽게 하기 등 후처리가 없다. | MCP 명령 목록 | 생성 후 국소 수정을 할 수 없다. |

**상용 툴과 비교**: World Creator와 Gaia는 지형을 "스탬프"로 쌓는다. 스탬프는 산, 계곡, 고원, 크레이터 같은 형태다. 노이즈는 fBm과 리지드 노이즈에 도메인 워프를 섞는다. 마지막에 열·수력 침식으로 계곡선과 퇴적 지형을 만든다.

**개선안**
1. **노이즈 스택**: 4~6 옥타브 fBm, 리지드 멀티프랙탈, 도메인 워프, 실수 오프셋을 쓴다. Burst Job으로 만들면 257²~1025² 해상도도 즉시 계산된다.
2. **지형 프리미티브(스탬프)**: `ridge`, `basin`, `valley`, `plateau`, `hill`, `cliff`, `ramp`를 둔다. 각각 위치(방위 또는 좌표), 크기, 높이, 경계 프로파일 곡선, 블렌드 모드(add, max, min, lerp)를 받는다. 레시피를 스탬프 리스트로 저장하면 다시 생성하고 후속 수정할 수 있다.
3. **평탄화 개선**: 기존 노이즈의 저주파를 줄이고 고주파 디테일은 남긴다(detail-preserving). 회전된 사각형, 원, 폴리곤 영역을 지원하고 경계 프로파일을 지정할 수 있게 한다.
4. **침식**: 열 침식 패스부터 시작한다. 구현이 쉽고 경사 분포가 자연스러워진다. 다음으로 파티클 기반 수력 침식을 넣는다. 침식 과정에서 퇴적·유량 마스크를 함께 출력해 스플랫과 식생 규칙의 입력으로 쓴다.
5. **해상도와 크기 옵션**: 128m 고정 크기([MapWorkspace.cs:67](../Assets/Scripts/MapTool/Editor/MapWorkspace.cs#L67))를 맵 생성 옵션으로 바꾼다.

### 2.2 지면 표면(스플랫)과 지형 셰이더

**현재 구현**: `map_paint_surface`는 사각형 안의 한 레이어에 1, 나머지에 0을 쓴다. [MapPipelineCommands.cs:150-155](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.cs#L150)

```csharp
for (int row = 0; row < rows; row++)
    for (int col = 0; col < columns; col++)
        weights[row, col, surface] = 1;
```

| 문제 | 근거 | 결과 |
| --- | --- | --- |
| 하드 사각형으로만 칠한다. 소프트 브러시, 경계 노이즈, 회전, 스플라인이 없다. | 위 코드 | 0.5m 텍셀의 계단형 직선 경계가 생긴다. 식생 밀도가 이 가중치를 곱하므로 풀밭도 사각형이 된다. |
| 새 맵과 테마 적용 시 전체를 레이어 0으로 칠한다. | [MapWorkspace.cs:70](../Assets/Scripts/MapTool/Editor/MapWorkspace.cs#L70), [MapResourceCommands.cs:42-45](../Assets/Scripts/MapTool/Editor/MapResourceCommands.cs#L42) | 기본 맵이 단색 잔디다. |
| 경사, 높이, 곡률 기반 자동 페인팅이 없다. | — | 절벽에도 잔디가 깔리고 골짜기에 흙이 모이지 않는다. |
| 레이어 텍스처가 128px 사인 패턴 플레이스홀더이고 2.5m마다 반복된다. | [TerrainSurfaceSample.cs:173-207](../Assets/Scripts/MapTool/Editor/TerrainSurfaceSample.cs#L173) | 반복이 눈에 띄고 재질감이 없다. |
| 셰이더는 URP Terrain Lit에 진흙·바퀴자국만 추가했다. triplanar, anti-tiling, 매크로 변조, 거리별 색 보정이 없다. | [MapTerrain.shader](../Assets/Scripts/MapTool/Runtime/MapTerrain.shader), [MapTerrainSurface.hlsl](../Assets/Scripts/MapTool/Runtime/MapTerrainSurface.hlsl) | 절벽에서 텍스처가 늘어나고 원거리 타일링이 보인다. |
| 한 테마당 최대 4개 표면이다. | [MapResourceCommands.cs:21](../Assets/Scripts/MapTool/Editor/MapResourceCommands.cs#L21) | 표면 다양성이 제한된다. |

**상용 툴과 비교**: MicroSplat은 stochastic(anti-tile) 샘플링, triplanar, 거리 리샘플링, 매크로 텍스처, 높이 블렌딩을 기본으로 제공한다. Gaia와 World Creator는 경사, 높이, 곡률, 유량, 노이즈 규칙을 조합해 스플랫을 자동으로 만든다.

**개선안**
1. **규칙 기반 스플랫**: 레이어마다 경사, 높이, 곡률(오목·볼록), 침식 유량 범위와 경계 smoothness, 노이즈 변조를 지정한다. 결과를 정규화해 알파맵을 만든다. 이 규칙을 테마에 저장해 "황무지", "폐광 마을"마다 표면 스타일을 자동 적용한다.
2. **소프트 페인팅 명령**: 원, 폴리곤, 스플라인 경로를 지원한다. 반경, falloff, 강도, 노이즈 경계를 받고 블렌드 모드(add, replace)를 고를 수 있게 한다. 길은 스플라인으로 칠하고, 높이 평탄화와 식생 제외를 함께 처리한다(2.6 참고).
3. **셰이더 보강**: stochastic 샘플링 또는 타일 회전으로 반복을 없앤다. 경사가 큰 곳에만 triplanar를 적용한다. 매크로 변조(저주파 색·명도 노이즈)를 넣고, 원거리에서 UV 스케일을 바꾼다.
4. **실제 텍스처 도입**: 이미 `Assets/Maps/forest_ground_04`, `rocky_trail` 등에 Poly Haven 텍스처가 있다. 여기서 Terrain Layer를 자동으로 만든다(5장).

### 2.3 식생 생성

**현재 구현**: [MapFoliageAuthoring.cs:39-66](../Assets/Scripts/MapTool/Editor/MapFoliageAuthoring.cs#L39)

```csharp
float stride = minSpacing / 0.6f;
float u = area.xMin + (x + 0.3f + Next(random) * 0.4f) * stride / size.x;   // 셀 중앙 40% 범위 지터
float acceptance = Next(random);                                             // 점마다 독립 확률
```

| 문제 | 근거 | 결과 |
| --- | --- | --- |
| 지터 그리드다. 각 점이 셀 중앙 40% 안에서만 움직여서 간격 검사가 사실상 아무것도 거르지 않는다. | 위 코드 | 행과 열이 보인다. 관목에서 특히 두드러진다. |
| 밀도는 점마다 독립 확률이다. 군집, 빈터, 밀도 그라디언트가 없다. | [MapFoliageAuthoring.cs:64-68](../Assets/Scripts/MapTool/Editor/MapFoliageAuthoring.cs#L64) | 고르게 흩뿌린 모양이 되어 자연 군락처럼 보이지 않는다. |
| 기존 Poisson 샘플러를 재사용하지 않는다. | [FoliageUtils.cs:99](../Assets/Scripts/FoliageEngine/Utils/FoliageUtils.cs#L99), [FoliageUtils.cs:208](../Assets/Scripts/FoliageEngine/Utils/FoliageUtils.cs#L208) | v2에서 해결한 패턴 문제가 새 맵 툴에서 다시 생긴다. |
| 규칙은 최대 경사, 구멍, 레이어 가중치, 사각형 제외 영역뿐이다. | [MapFoliageAuthoring.cs:69-76](../Assets/Scripts/MapTool/Editor/MapFoliageAuthoring.cs#L69) | 높이 밴드, 경계 falloff, 건물 주변 밀도 램프가 없다. 샘플에서는 z=0.5 직선 경계가 생긴다([MapFoliageSample.cs:20-29](../Assets/Scripts/MapTool/Editor/MapFoliageSample.cs#L20)). |
| 기본 시드가 모든 영역에서 397이고, 테마로 만든 영역도 시드를 지정하지 않는다. | [MapFoliageLayer.cs:14](../Assets/Scripts/MapTool/Runtime/MapFoliageLayer.cs#L14) | 영역마다 같은 지터 패턴이 반복된다. |
| 회전은 Yaw만 있고 지면 법선으로 기울이지 않는다. 인스턴스별 색 변화가 없다. 한 규칙에 프리팹 하나다. | [MapFoliageLayer.cs:32](../Assets/Scripts/MapTool/Runtime/MapFoliageLayer.cs#L32) | 경사면에서 어색하고 단조롭다. |

**개선안**
1. **샘플링**: `FoliageUtils`의 Poisson 샘플러를 공용 Runtime/Editor 유틸로 옮겨 재사용한다. 대규모 영역에는 타일 단위 Poisson 패턴(blue noise 타일)을 쓰면 빠르다.
2. **밀도 필드**: 레이어 가중치, 저주파 노이즈(군락), 고주파 노이즈(개체), 경사·높이 곡선, 영역 경계 falloff, 건물·길 거리 램프를 곱해 밀도 필드를 만든다. 수락 판정은 이 필드로 한다.
3. **종 혼합과 생태 규칙**: 한 규칙에 여러 프리팹과 가중치를 둔다. 큰 개체(나무) 주변에 작은 개체(관목, 고사리)가 군집하는 "부모-자식 산포"를 지원한다. 나무 그늘 아래는 풀 밀도를 낮춘다.
4. **변화**: 스케일은 정규분포를 쓰고, 노이즈 필드와 연동해 군락 중심일수록 크게 한다. 법선 기울기 비율을 조절할 수 있게 하고, 인스턴스 색 변화 값을 추가한다.
5. **시드**: 영역 ID에서 해시해 시드를 정한다. 같은 시드라도 영역마다 다른 패턴이 나오게 한다.

### 2.4 식생 렌더링과 셰이더

| 문제 | 근거 | 결과 |
| --- | --- | --- |
| 모든 배치에서 그림자가 꺼져 있다. | [MapFoliageRenderer.cs:73](../Assets/Scripts/MapTool/Runtime/MapFoliageRenderer.cs#L73), [:82](../Assets/Scripts/MapTool/Runtime/MapFoliageRenderer.cs#L82) | 관목과 나무가 지면에 붙여 놓은 것처럼 보인다. |
| LOD, 거리 컬링, 페이드가 없고 배치마다 머티리얼을 복제한다. | [MapFoliageRenderer.cs:59-126](../Assets/Scripts/MapTool/Runtime/MapFoliageRenderer.cs#L59) | 원거리 품질과 성능이 나쁘다. |
| 기존 FoliageEngine의 indirect·컴퓨트 컬링 경로를 쓰지 않고 인스턴스를 씬 YAML에 직접 직렬화한다. | [FoliageRenderGroup.cs](../Assets/Scripts/FoliageEngine/Rendering/FoliageRenderGroup.cs), [map-tool-spec.md:35](./map-tool-spec.md) | README의 30만 개 성능을 새 맵에서 쓸 수 없다. 데모 씬은 1.5MB다. |
| 샘플 풀은 URP Lit 단색 삼각형 8개이고 텍스처, 알파, 바람, 그라디언트가 없다. | [MapFoliageSample.cs:58-97](../Assets/Scripts/MapTool/Editor/MapFoliageSample.cs#L58) | 풀처럼 보이지 않는다. |
| SealM2 Grass 셰이더의 indirect 경로에 결함이 있다. 탄젠트로 노멀을 계산하고, 바람·상호작용이 indirect에서 꺼진다. DepthOnly에 `INDIRECT_INSTANCING_ON` variant가 없고, DepthNormals는 고정 노멀을 쓴다. | [Grass_LitForwardPass.hlsl:65-74](../Assets/00_Graphics/TA/Shaders/HLSL/SealM2_Grass/Grass_LitForwardPass.hlsl#L65), [SealM2_Grass.shader:410](../Assets/00_Graphics/TA/Shaders/HLSL/SealM2_Grass/SealM2_Grass.shader#L410), [:435-451](../Assets/00_Graphics/TA/Shaders/HLSL/SealM2_Grass/SealM2_Grass.shader#L435) | 셰이더를 바꿔도 조명, SSAO, Depth Priming이 틀린다. |
| 풀 조명이 단순 Lambert다. 투과(translucency)와 wrap이 없고, 랜덤 색 코드는 주석 처리되어 있다. | [Grass_LitInput.hlsl:248](../Assets/00_Graphics/TA/Shaders/HLSL/SealM2_Grass/Grass_LitInput.hlsl#L248) | 역광에서 풀이 어둡고 단조롭다. |

**개선안**: 먼저 SealM2 셰이더를 고친다. indirect 경로에서 노멀을 올바르게 계산하고 바람을 적용하며, Depth와 DepthNormals variant를 추가하고, 투과·랜덤 색·그라디언트를 넣는다. 그다음 `MapFoliageLayer` 데이터를 FoliageEngine 렌더링 경로(컴퓨트 컬링, LOD, 그림자 옵션)에 연결한다. 인스턴스 데이터는 씬 YAML 대신 맵 전용 바이너리 에셋으로 옮긴다. 이는 스펙의 "GPU 인스턴싱 데이터를 씬에서 참조"와도 일치한다.

### 2.5 프리팹 배치

| 문제 | 근거 | 결과 |
| --- | --- | --- |
| 피벗 한 점만 높이에 맞춘다. 기반을 평탄화하지 않고 법선 정렬도 하지 않는다. 최대 경사 20°까지 허용한다. | [MapPrefabAuthoring.cs:150-155](../Assets/Scripts/MapTool/Editor/MapPrefabAuthoring.cs#L150), [MapPrefabPalette.cs:23](../Assets/Scripts/MapTool/Runtime/MapPrefabPalette.cs#L23) | 5.5m 건물의 모서리가 1~2m 떠 있거나 파묻힌다. |
| 좌표를 직접 지정해 하나씩만 놓는다. 산포, 군집, 길을 향한 방향 맞추기, 스케일 변화가 없다. | [MapPipelineCommands.cs:199-209](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.cs#L199) | 바위나 잔해를 수십 개 놓으려면 명령을 수십 번 호출해야 한다. |
| 샘플 건물과 프롭이 모두 기본 Cube 조합이다. | [MapPrefabSample.cs:34-94](../Assets/Scripts/MapTool/Editor/MapPrefabSample.cs#L34) | 화면 품질 상한이 낮다. |

판정 로직(바닥 면적 경사, 구멍, SAT 겹침)은 잘 되어 있다. 다만 나쁜 위치를 거를 뿐 레이아웃을 개선하지는 않는다.

**개선안**
1. **지면 적합**: 배치할 때 바닥 면적 아래 지형을 평탄화한다(foundation pad와 falloff, undo 포함). 또는 자연물은 법선 정렬, 건물은 Y 회전만 쓰도록 선택하게 한다.
2. **산포 명령**: 영역, 규칙, 개수 또는 밀도를 받아 Poisson으로 여러 개를 배치한다. 기존 판정을 그대로 통과시킨다.
3. **관계 배치**: "광장 둘레", "길을 따라", "건물 옆" 같은 앵커 기반 배치와 출입구가 길을 향하도록 자동 회전한다.

### 2.6 씬 분위기와 없는 기능

- **조명**: 새 맵은 flat ambient `(0.52, 0.54, 0.60)`만 설정한다([MapWorkspace.cs:93-94](../Assets/Scripts/MapTool/Editor/MapWorkspace.cs#L93)). 스카이박스, 그라디언트·스카이 ambient, 반사 프로브, 포스트프로세싱 Volume(톤매핑, 컬러 그레이딩, SSAO, 블룸)이 없다. 그래서 화면이 회색으로 평평해 보인다. **이 항목이 들이는 비용 대비 효과가 가장 크다.** 테마별 "분위기 프리셋"으로 조명 방향·색, 안개, Volume 프로파일을 함께 저장하는 것을 권장한다. 현재 `map_set_fog`는 undo도 되지 않는다([MapPipelineCommands.Generation.cs:102-106](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.Generation.cs#L102)).
- **길·강·물**: 스플라인 기반 길 생성이 없다. 길 하나로 높이 평탄화, 표면 페인트, 식생 제외, 이동 비용 감소를 함께 처리해야 하는데 이 기능이 없다. 강·호수·수면도 없다. 맵 구성에서 가장 눈에 띄는 요소다.
- **길찾기 결과의 반영**: A* 결과는 검증에만 쓰인다. 경로를 길로 바꾸는 "경로 → 길 스플라인" 흐름을 만들면 "입구에서 광장까지 길을 내줘" 같은 프롬프트를 처리할 수 있다. 4방향·동일 비용이라 경로가 계단 모양이 되는 점([MapNavigationGrid.cs:20-21](../Assets/Scripts/MapTool/Runtime/MapNavigationGrid.cs#L20))도 8방향, 경사 비용, 경로 스무딩으로 보완한다.

---

## 3. 툴 외형과 UI

### 3.1 시각 언어가 통일되지 않음

| 창 | 기술 | 문제 |
| --- | --- | --- |
| Map Workspace ([MapWorkspaceWindow.uxml](../Assets/Scripts/MapTool/Editor/MapWorkspaceWindow.uxml)) | UI Toolkit, UXML·USS | 하나의 긴 ScrollView에 기본 컨트롤과 폴드아웃만 있다. 아이콘, 탭, 썸네일, 단계 표시가 없다. USS는 여백 설정뿐이다. |
| Map Resource Manager ([MapResourceManagerWindow.cs](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs)) | C#으로 빌드한 UI Toolkit | 다크 테마를 C#과 USS에 하드코딩했다([:42](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L42)). Light 스킨을 무시한다. 전역 `Button` 셀렉터가 PropertyField 내부 버튼까지 바꾼다. |
| Mesh Grass Builder ([GrassBuilderWindow.cs](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs)) | IMGUI | 고정 폭 기본 버튼을 나열했다. 한글과 영어 라벨이 섞여 있고 `Croped`, `Tilling` 같은 오타가 있다. |
| Foliage Day ([FoliageDayWindow.cs](../Assets/Scripts/FoliageEngine/Editor/FoliageDayWindow.cs)) | IMGUI + GUISkin | 절대 Rect로 카드를 배치한다. 탭 제목을 매 프레임 모드명으로 덮어쓴다. |

**깨진 문자열**: `·` 구분자가 CP949로 잘못 해석되어 소스에 `쨌`으로 저장되어 있다. UI에 그대로 보인다.
- [MapResourceManagerWindow.cs:114](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L114) `string.Join(" 쨌 ", record.climates)`
- [:143](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L143) `"Review import 쨌 {results.Count} candidates"`
- [:129](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L129) `"Missing asset ??reconnect in details"`

**비전문적 문구**: `"저기요!"`, `"팔레트가 비어있어요."`([FoliageDayWindow.cs:1054](../Assets/Scripts/FoliageEngine/Editor/FoliageDayWindow.cs#L1054)), `"네" / "아녀"`([:413](../Assets/Scripts/FoliageEngine/Editor/FoliageDayWindow.cs#L413)), 베이크 완료 창의 "당신의 CPU 점수"([GrassBuilderWindow.cs:806-813](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L806)).

### 3.2 Scene 뷰 편집과 피드백 부족

- **클릭으로 배치할 수 없다.** 프리팹 위치, 수동 식생, 제외 영역, 이동 차단 마스크가 모두 `SceneView.lastActiveSceneView.pivot`(뷰 중심) 기준이다([MapPrefabWorkspacePanel.cs:52-56](../Assets/Scripts/MapTool/Editor/MapPrefabWorkspacePanel.cs#L52), [MapFoliageWorkspacePanel.cs:46-67](../Assets/Scripts/MapTool/Editor/MapFoliageWorkspacePanel.cs#L46)). 제외 영역과 마스크는 정사각형만 가능하다.
- **시각화되지 않는 데이터**: 식생 규칙 영역, 식생 제외 영역, 베이크 전 수동 마스크, 평탄화 사각형, 입구·광장 랜드마크. 모두 `RectField`나 기본 Inspector에 숫자로만 보인다.
- `EditorTool`, Scene View Overlay, 툴바를 쓰지 않는다. `Handles`를 쓰는 곳은 배치 미리보기와 내비게이션 오버레이뿐이다.
- **진행률 표시가 없다.** 최대 50만 샘플인 식생 생성, 최대 100만 셀인 내비게이션 베이크, 리소스 스캔이 진행률 없이 동기 실행된다.
- **갱신 필요 상태가 보이지 않는다.** MCP는 `needsNavigationBake`, `needsFoliageBake`를 반환하지만 Workspace UI에는 표시가 없다.
- **상태 메시지가 화면 밖에 뜬다.** 메시지는 ScrollView 맨 위 HelpBox 하나에만 표시되어 아래쪽 패널에서 실행한 결과가 보이지 않는다. 예외도 일부 타입만 잡는다([MapWorkspaceWindow.cs:169-170](../Assets/Scripts/MapTool/Editor/MapWorkspaceWindow.cs#L169)).
- **Resource Manager**
  - 썸네일이 비동기로 로드된 뒤 다시 그리지 않아 작은 아이콘으로 남는다([:104](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L104)).
  - 검색어를 입력할 때마다 카탈로그 재로드와 전체 UI 재생성이 일어난다([:50](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L50)).
  - 선택 하이라이트를 버튼 텍스트 비교로 판단해 이름이 같은 태그와 테마가 함께 강조된다([:180-182](../Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.cs#L180)).

### 3.3 워크플로 마찰

UI만으로 맵 하나를 완성하려면 대략 **30회 이상 조작하고, 기본 Inspector를 3번 오가며, 좌표를 직접 입력해야 한다.** 단계는 맵 생성, 높이 필드 8개, Terrain Inspector로 이동해 페인팅, 건물마다 검색·선택·피벗 이동·미리보기·배치, `MapFoliageLayer` Inspector에서 Rect 입력, `MapNavigation` Inspector에서 랜드마크 입력, 베이크, 검사, 저장 순이다.
- 표면 페인팅 규칙, 안개, 지형 샘플, 내비게이션 이미지는 MCP에서만 쓸 수 있다. 사람과 AI의 기능이 일치하지 않는다.
- 맵 생성 방식이 두 가지다. Workspace는 Single 씬, Resource Manager는 Additive다.
- "Grass Builder" 메뉴 하나가 상황에 따라 서로 다른 두 툴을 연다([GrassBuilderWindow.cs:63-72](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L63)).

### 3.4 레거시 에디터 버그(결과물에 직접 영향)

1. **Grass Builder 지터가 대각선으로만 이동한다.** X와 Z에 같은 난수를 쓴다([GrassBuilderWindow.cs:832-833](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L832)). 메시 맵에서 생성한 풀이 대각선 줄무늬로 보이는 원인이다.
   ```csharp
   var randomPos = Random.Range(randPosOffset.x, randPosOffset.y);
   var randomOffset = new Vector3(randomPos, 0, randomPos);
   ```
2. **Grass Builder 스케일 슬라이더 범위가 0~1이다.** 기본값 (0.8, 1.2)의 최대가 잘린다([:410](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L410), [:55](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L55)). 또 팔레트 슬롯 0만 베이크한다([:14](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L14)).
3. **Grass Builder 노이즈 UI가 호출되지 않는다.** `DrawNoiseProperties()`를 부르는 곳이 없어 노이즈 회전, 타일링, 오프셋을 조절할 수 없다([:372-388](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L372)).
4. **Grass Builder 오버레이 머티리얼이 null이 될 수 있다.** 창을 다시 열면 기존 OverlayMesh에 null 머티리얼을 할당해 DensityMap 생성이 멈춘다([:503-505](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L503)).
5. **Foliage Day가 스크립트 재컴파일 후 동작을 멈춘다.** `duringSceneGui` 구독과 GUISkin 로드가 `ShowWindow`에서만 일어난다([FoliageDayWindow.cs:166](../Assets/Scripts/FoliageEngine/Editor/FoliageDayWindow.cs#L166), [:228](../Assets/Scripts/FoliageEngine/Editor/FoliageDayWindow.cs#L228)). 도메인 리로드 후 NRE가 나고 브러시가 멈춘다. 창을 다시 열면 이벤트가 중복으로 구독된다.
6. **FoliageEngine 전체에 Undo가 없다.** `Undo.` 호출이 0건이다. Foliage Day 브러시 획을 되돌릴 수 없다. 스펙 [:83](./map-tool-spec.md)의 "한 획 단위 undo"를 충족하지 못한다.

### 3.5 UI 개선안

1. **디자인 시스템 하나로 통일**: 모든 창을 UI Toolkit으로 옮긴다. 공용 USS 변수(색, 간격, 반경)와 Unity 기본 스킨 변수를 따라 Light와 Dark를 자동 대응한다. 섹션 헤더, 카드, 상태 배지, 아이콘 버튼 같은 공용 컴포넌트를 만든다. 라벨 언어는 한 가지로 통일하고(한국어 권장, 용어집 운영), 문구 톤을 정리한다.
2. **단계형 워크스페이스**: 좌측에 단계 탭(지형 → 표면 → 배치 → 식생 → 길찾기 → 분위기 → 검증·저장)을 둔다. 단계마다 "완료, 갱신 필요, 오류" 배지를 표시하고, 상단에 맵 요약 카드(크기, 시드, 개체 수, 마지막 베이크 시각)를 둔다. Inspector로 옮겨 가지 않도록 필요한 필드를 패널 안에 직접 넣는다.
3. **Scene 뷰 직접 편집**
   - `EditorTool`을 지형 스탬프, 표면 브러시, 배치, 영역, 마스크, 경로별로 하나씩 만든다.
   - 클릭이나 드래그로 위치와 영역을 지정하고, 핸들로 크기와 회전을 조절한다.
   - Scene Overlay에 현재 도구 옵션과 레이어 표시 토글(규칙 영역, 제외, 마스크, 경사 히트맵, 내비게이션 그리드)을 둔다.
4. **피드백**: 장시간 작업에는 진행률과 취소를 붙인다(`EditorUtility.DisplayCancelableProgressBar` 또는 `Progress` API). 오류는 해당 패널 안에 인라인으로 표시한다. 작업이 끝나면 Scene 뷰 토스트로 결과(생성 개수, 소요 시간)를 알린다.
5. **리소스 브라우저**: 카드 그리드와 리스트를 전환할 수 있게 한다. 썸네일 로드가 끝나면 다시 그린다. 검색은 디바운스하고 목록만 갱신한다. 드래그 앤 드롭 대상을 검증한다. 상세 패널은 접을 수 있게 한다. 스펙 후속 UX 항목이 이에 해당한다.

---

## 4. AI(MCP) 프롬프트 생성

### 4.1 명령 설계: 의도를 표현할 수 없음

`map_*` 명령 36개([MapPipelineCommands.cs](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.cs), [MapPipelineCommands.Generation.cs](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.Generation.cs), [MapResourceCommands.cs](../Assets/Scripts/MapTool/Editor/MapResourceCommands.cs))는 모두 저수준이다.

- **지형**: `map_generate_heights`는 시드, 기준 높이, 진폭, 주파수, 평탄화 사각형 하나만 받는다. "북쪽 산등성이" 같은 의도를 숫자로 바꾸는 것은 전부 AI 몫인데, 바꿔도 표현할 수단이 없다. 실제로 Ashline 맵은 외부 RAW로 지형을 만들었다(`Logs/AshlineMcp.log`).
- **표면**: 정수 레이어 인덱스와 사각형만 받는다. 이름이나 규칙으로 지정할 수 없다.
- **배치**: 한 번 호출에 하나씩, 좌표를 직접 넣어야 한다. Ashline은 프롭 14개에 검색·미리보기·배치를 반복해 약 40회 왕복했다.
- **좌표계가 섞여 있다.** 높이, 페인트, 식생 규칙은 0~1 정규화 좌표이고, 배치, 제외, 마스크, 경로는 월드 미터다.
- **되돌릴 방법이 없다.** 식생 영역, 제외 영역, 이동 마스크, 수동 식생을 지우거나 편집하는 명령이 없어 추가만 할 수 있다.
- **일괄 갱신이 없다.** 높이를 다시 생성해도 배치물이 지면에 다시 맞춰지지 않는다. 전체 재베이크 명령도 없다.

### 4.2 결과를 볼 수 없음

- 이미지를 반환하는 명령은 `map_navigation_image`([MapPipelineCommands.Generation.cs:200-230](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.Generation.cs#L200)) 하나다. 이 이미지는 Boundary, Hole, Prefab, Manual 블록만 칠한다. **경로 단절의 가장 흔한 원인인 경사와 단차 차단은 이미지에 보이지 않고** 통행 가능한 초록색으로 나온다. 경로, 랜드마크, 출입구 오버레이도 없다.
- 지형, 스플랫, 식생 밀도, 배치물을 탑뷰나 원근으로 캡처하는 명령이 없다. `map_sample_terrain`은 한 번에 한 점만 읽는다.
- 경로를 찾지 못하면 이유만 반환하고 끊어진 위치는 알려주지 않는다([:261-277](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.Generation.cs#L261)). 스펙 [:135](./map-tool-spec.md)의 "AI가 끊긴 곳을 찾아 고친다"를 할 수 없다.
- 리소스 검색 결과에 썸네일과 설명이 없다. 카탈로그의 description은 모두 비어 있다.

### 4.3 안정성과 Undo

- `map_create`에 theme을 넘기면 테마를 적용하기 **전에** 맵 정보를 만들어 반환한다. 미리보기 오류도 무시하고, 적용이 실패해도 맵이 이미 생성되어 있어 원자적이지 않다([MapPipelineCommands.cs:22-24](../Assets/Scripts/MapTool/Editor/MapPipelineCommands.cs#L22)).
- 명령 단위 Undo 그룹이 없고 `undo`, `begin`, `commit` 명령도 없다. 스펙 [:83](./map-tool-spec.md)의 "AI의 여러 명령을 한 작업 단위로 되돌리기"를 충족하지 못한다. `map_set_fog`와 테마 적용(팔레트 에셋 생성, 알파맵)은 되돌릴 수 없다.
- 도메인 리로드 중에 Pipeline 호출이 `ObjectDisposedException`으로 유실된다(`Logs/Editor.log`).
- MCP 클라이언트에 도구 223개가 노출되고 그중 map 명령은 일부다. 도구 목록에 잡음이 많다.

### 4.4 개선안: "의도 → 생성 → 관찰 → 평가 → 수정" 루프

1. **`map_capture`(최우선)**
   - 모드: 탑뷰 정사영, 지정 방향 원근, 레이어별(높이 음영, 경사 히트맵, 스플랫, 식생 밀도, 배치물, 내비게이션 + 경로).
   - 그리드 좌표 눈금과 방위 표시를 넣어 AI가 "북동쪽 (0.7, 0.8)"처럼 위치를 말할 수 있게 한다.
   - 캡처할 때 LOD Bias를 잠깐 바꾸는 기존 노하우(README)를 재사용한다.
2. **의도 기반 명령**
   - `map_terrain_feature`: 종류(ridge, basin, valley, plateau, cliff), 방위나 좌표, 크기, 높이, 경계.
   - `map_paint_by_rule`: 레이어 이름, 경사·높이·곡률·노이즈 규칙.
   - `map_scatter`: 리소스 검색어나 ID, 영역, 밀도·개수, 군집도.
   - `map_road`: 점 목록이나 랜드마크, 폭, 표면 레이어. 높이 평탄화, 페인트, 식생 제외, 이동 비용을 함께 처리한다.
   - `map_place_near`: 앵커, 관계(around, along, facing).
   - `map_set_atmosphere`: 프리셋 또는 시간대, 날씨.
3. **트랜잭션과 상태 관리**: `map_begin`, `map_commit`, `map_undo`, `map_diff`를 둔다. 영역, 제외, 마스크, 규칙마다 `remove`와`edit`를 제공한다. `map_rebuild`로 높이 변경 후 배치물 재적합, 식생, 내비게이션을 한 번에 다시 만든다. 좌표계는 한 가지로 통일하거나 모든 명령이 둘 다 받게 한다.
4. **자가 평가 지표 반환**: 명령 결과에 정량 지표를 담는다. 표면 비율, 식생 커버리지, 경사 분포 히스토그램, 평탄 영역 비율, 경로 단절 지점과 도달 가능 경계, 배치 실패 위치와 원인이다. AI는 이 수치와 캡처 이미지를 보고 스스로 수정한다.
5. **프롬프트 가이드와 예제**: MCP 서버 설명이나 별도 리소스에 "맵 작성 순서, 좌표 규약, 명령 조합 예제(폐광 마을, 황무지, 숲 계곡)"를 넣는다. 도구 목록은 `map_` 접두어로 필터링하거나 그룹화해 잡음을 줄인다.

---

## 5. 콘텐츠·에셋 파이프라인

| 항목 | 현재 상태 |
| --- | --- |
| 건물·프롭 | 모두 기본 Cube 조합이다. Ashline Relay Tower는 41개, Mining 오두막은 각 4개. |
| 식생 | 절차적 단색 메시 2종(Meadow Grass, Ashline Scrub). SealM2 셰이더를 쓰지 않는다. |
| 지면 | 생성한 사인 패턴 4종(Grass, DrySoil, Mud, Gravel). 모든 맵과 테마가 같은 4개를 공유한다. |
| 카탈로그 | 리소스 15개, 테마 2개. description이 모두 비어 있다. 한·영 태그가 중복되고 별칭 처리가 없다. |
| 새로 들어온 Poly Haven 원본 | `Assets/Maps`에 8개 폴더가 있다(fern, forest_ground, grass_medium, pine_sapling, rock_moss, rocky_trail, tree_small, tree_stump). `.meta`가 없어 아직 import되지 않았다. 코드가 맵 폴더로 쓰는 위치에 있다([MapWorkspace.cs:12](../Assets/Scripts/MapTool/Editor/MapWorkspace.cs#L12)). `pine_sapling_medium_1k.fbx`는 198MB, `tree_small_02_1k.fbx`는 75MB이고 노멀·러프니스는 EXR이다. |
| `Assets/Tree.prefab` | 레거시 Tree Creator 나무다. URP에 맞지 않고 어떤 맵에서도 쓰지 않는다. |

**개선안**
1. **위치 정리**: 외부 원본을 `Assets/Map Resources/Source/<이름>`으로 옮긴다. `Assets/Maps`는 맵 전용으로 남긴다.
2. **임포트 파이프라인**(스펙의 "텍스처 묶음에서 Terrain Layer 생성" 확장)
   - 텍스처 묶음 → Terrain Layer: 디퓨즈, 노멀, 마스크(AO·러프니스·높이) 패킹, EXR → PNG/TGA 변환, 타일 크기 추정.
   - FBX → 프리팹: 폴리곤 수 점검, LOD Group 생성(외부 툴이나 Unity Mesh Simplifier), 콜라이더, 바닥 면적 자동 계산, 카탈로그 등록 및 분류·태그 추정.
   - 식생 메시 → 인스턴싱용 머티리얼: SealM2 Grass 또는 수정한 식생 셰이더, 바람 파라미터 기본값.
3. **카탈로그 품질**: description과 태그 별칭 사전(예: `wasteland` ↔ `황무지`)을 채운다. AI가 썸네일을 보고 태그와 설명을 제안하는 `map_describe_resource`를 추가한다.
4. **목표 수준의 샘플 맵**: 실제 에셋으로 "숲 계곡"과 "황무지" 기준 맵을 하나씩 만든다. 이후 개선의 회귀 비교 기준(캡처 이미지)으로 쓴다.

---

## 6. 아키텍처·코드 품질·테스트

- **UI와 MCP에 로직이 중복된다.** 기본 입구·광장 좌표가 3곳에 다른 값으로 있다([MapNavigationWorkspacePanel.cs:71-72](../Assets/Scripts/MapTool/Editor/MapNavigationWorkspacePanel.cs#L71), [MapNavigationAuthoring.cs:20-21](../Assets/Scripts/MapTool/Editor/MapNavigationAuthoring.cs#L20), [MapNavigation.cs:13-14](../Assets/Scripts/MapTool/Runtime/MapNavigation.cs#L13)). 수동 식생 심기, 연결 검사, 높이 레시피 생성, 내비게이션 색상도 두 군데에서 따로 구현했고 일부는 동작이 다르다. UI는 Authoring 계층만 호출하도록 정리한다.
- **경로 하드코딩**: UXML, USS, GUISkin을 `Assets/...` 절대 경로로 로드한다. UPM으로 배포할 수 없으므로 `AssetDatabase.GUIDToAssetPath`나 패키지 상대 경로로 바꾼다.
- **어셈블리**: FoliageEngine에 asmdef가 없고 MapTool을 역참조한다([GrassBuilderWindow.cs:66-68](../Assets/Scripts/FoliageEngine/Editor/CustomEditor/GrassBuilderWindow.cs#L66)). 런타임 어셈블리에 데모 스크립트(`TireTrackDemo.cs`)가 섞여 있다. 내보내기 기능(스펙 7장)은 아직 시작하지 않았다. 맵 폴더가 공용 샘플 폴더의 레이어·팔레트를 참조하므로 맵 단위로 독립되어 있지도 않다.
- **코드 품질**
  - god class: `FoliageDayWindow.cs` 1194줄(창 두 개가 한 파일), `GrassBuilderWindow.cs` 855줄(UI, 텍스처, SDF, 메시, BVH, 베이크, IO가 한 클래스).
  - `MapResourceManagerWindow.cs`에 280자 한 줄 람다가 있다.
  - 오타 식별자: `ApplyMaerialProperties`, `InitGeomentry`, `SDFTexutreBaker` 등.
  - `MapNameChanger.cs` 파일 안의 클래스 이름이 `TerrainTileRenamer`다.
- **테스트**: Edit 모드 테스트 6개가 핵심 흐름을 덮는다. 없는 범위는 리소스 명령 9개 전부, `map_create`+theme, 오류·인자 검증 경로, 여러 명령에 걸친 undo, 이미지 내용, 렌더러, PlayMode 경로 조회, 내보내기다. 생성기를 교체할 때는 시드 결정성과 통계 지표(경사 분포, 커버리지, 최근접 간격 분포)를 검사하는 테스트를 함께 추가한다.

---

## 7. 개선 로드맵

### P0: 빠른 효과 (1~2주 추정)
- 인코딩이 깨진 문자열, 비전문적 문구 정리.
- Grass Builder 버그 4건과 Foliage Day 도메인 리로드 버그 수정.
- 식생 그림자 켜기, 시드를 영역 ID에서 파생.
- 식생 샘플링을 Poisson으로 교체하고 노이즈 밀도 마스크 추가.
- fBm 옥타브와 실수 오프셋, 소프트 경계 페인트(원형 브러시와 falloff).
- 새 맵의 기본 분위기: 스카이박스, 그라디언트 ambient, Volume(톤매핑, 컬러 그레이딩, SSAO).
- `map_capture` 탑뷰·레이어 캡처, `map_navigation_image`에 경사 차단과 경로 오버레이 추가.
- `map_create`+theme 반환·원자성 버그 수정.

### P1: 생성 품질 (3~6주 추정)
- 지형 스탬프 프리미티브, 리지·도메인 워프, 열·수력 침식.
- 규칙 기반 자동 스플랫과 테마별 표면 규칙.
- 지형 셰이더 anti-tiling, triplanar, 매크로 변조.
- Poly Haven 임포트 파이프라인(Terrain Layer, 프리팹, LOD), 실제 에셋 기준 맵 2개.
- SealM2 셰이더 indirect 경로 수정. MapFoliage를 FoliageEngine 컬링·LOD 경로에 통합하고 바이너리 데이터 에셋으로 이전.
- 프리팹 기반 평탄화와 법선 정렬, `map_scatter`.
- 스플라인 길(높이, 표면, 식생, 이동 비용 연동).

### P2: UX (3~4주 추정)
- 공용 USS 디자인 시스템, 모든 창을 UI Toolkit으로 이전.
- 단계형 워크스페이스, 상태 배지, 갱신 필요 표시, 인라인 오류, 진행률.
- `EditorTool`(스탬프, 브러시, 배치, 영역, 마스크, 경로)과 Scene Overlay 레이어 토글.
- 리소스 브라우저 카드 그리드, 썸네일 갱신, 검색 디바운스.
- Foliage Day 브러시 Undo, 기능 단위 클래스 분할.

### P3: AI 루프 (3~4주 추정)
- 의도 기반 명령(`map_terrain_feature`, `map_paint_by_rule`, `map_road`, `map_place_near`, `map_set_atmosphere`).
- 트랜잭션(`map_begin`, `map_commit`, `map_undo`, `map_diff`), 삭제·편집 명령, `map_rebuild`.
- 결과에 자가 평가 지표 포함, 경로 단절 지점 반환.
- MCP 프롬프트 가이드와 예제 시나리오 3종, 회귀 비교용 캡처 기준.

> 규모는 1인 기준 추정치다. 실제 일정은 에셋 확보와 셰이더 작업 범위에 따라 달라진다.

---

## 부록: 상용 툴 기능 대비

| 기능 | Gaia / World Creator | MicroSplat | Planting Day 현재 |
| --- | --- | --- | --- |
| 다중 옥타브·리지·워프 노이즈 | ○ | — | ✕ (단일 옥타브 Perlin) |
| 스탬프 기반 지형 형태 | ○ | — | ✕ (평탄화 사각형 1개) |
| 침식 | ○ | — | ✕ |
| 규칙 기반 자동 스플랫 | ○ | ○(프로시저럴 텍스처링) | ✕ (하드 사각형 수동) |
| anti-tiling / triplanar | — | ○ | ✕ |
| 식생 Poisson·군집 산포 | ○ | — | △ (기존 엔진에는 Poisson이 있으나 맵 툴은 지터 그리드) |
| 식생 GPU 인스턴싱·컬링 | △ | — | △ (엔진에는 있으나 맵 툴은 미통합) |
| 오브젝트 산포·규칙 배치 | ○ | — | ✕ (좌표 수동, 1개씩) |
| 길·강 스플라인 | ○ | △ | ✕ |
| 분위기·조명 프리셋 | ○ | — | ✕ (안개만) |
| 결과 미리보기·캡처 | ○ | ○ | △ (배치 바닥 면적, 내비게이션 마스크만) |
| 이동 가능성·경로 검증 | ✕ | ✕ | ○ (A*와 연결 검사, **차별점**) |
| AI·자연어 제어 | ✕ | ✕ | △ (명령은 있으나 저수준이고 피드백이 없음, **차별점 후보**) |

**정리**: 생성 품질은 상용 툴보다 크게 뒤처진다. 대신 "길찾기 검증"과 "AI 제어"는 상용 툴에 없는 강점이다. 생성기와 에셋을 P0~P1 수준으로 끌어올리고, `map_capture`와 의도 기반 명령으로 AI 루프를 완성하면 차별화된 툴이 될 수 있다.
