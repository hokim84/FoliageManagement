#ifndef FILE_FOREST_VTXANIM
#define FILE_FOREST_VTXANIM

//UnityPerMaterial
//float _WindElasticityLvlB;
//float _WindElasticityLvl0;
//float _WindElasticityLvl1;
//float _WindRangeLvlB;
//float _WindRangeLvl0;
//float _WindRangeLvl1;
//float _WindFlutterElasticity;
//float _WindFlutterScale;
//float _WindFlutterPhase;
//float _WindFlutterPeriodScale;
//float _WindFakeSingleObjectPivot;

//
CBUFFER_START(GlobalWindParams)

float4x4 _WindData_0;
#define _WindData_0_0 _WindData_0[0]
#define _WindData_0_1 _WindData_0[1]
//float4 _WindData_0_0;
//float4 _WindData_0_1;
#define _WindDirection			_WindData_0_0.xyz
#define _WindEnabled			_WindData_0_0.w
#define _WindDirectionStable	_WindData_0_1.xyz
//#define _WindTime				_WindData_0_1.w
//float3 _WindDirection;
//float _WindEnabled;
//float3 _WindDirectionStable;
//float _WindTime;

float4x4 _WindData_1;
#define _WindData_1_0 _WindData_1[0]
#define _WindData_1_1 _WindData_1[1]
#define _WindData_1_2 _WindData_1[2]
#define _WindData_1_3 _WindData_1[3]
//float4 _WindData_1_0;
//float4 _WindData_1_1;
//float4 _WindData_1_2;
//float4 _WindData_1_3;
#define _WindBaseStrength                _WindData_1_0.x
#define _WindBaseStrengthOffset			 _WindData_1_0.y
#define _WindBaseStrengthPhase			 _WindData_1_0.z
#define _WindBaseStrengthPhase2			 _WindData_1_0.w
#define _WindBaseStrengthVariancePeriod	 _WindData_1_1.x
#define _WindGustStrength				 _WindData_1_1.y
#define _WindGustStrengthOffset			 _WindData_1_1.z
#define _WindGustStrengthPhase			 _WindData_1_1.w
#define _WindGustStrengthPhase2			 _WindData_1_2.x
#define _WindGustStrengthVariancePeriod	 _WindData_1_2.y
#define _WindGustInnerCosScale			 _WindData_1_2.z
#define _WindFlutterStrength			 _WindData_1_2.w
#define _WindFlutterGustStrength		 _WindData_1_3.x
#define _WindFlutterGustStrengthOffset	 _WindData_1_3.y
#define _WindFlutterGustStrengthScale	 _WindData_1_3.z
#define _WindFlutterGustVariancePeriod	 _WindData_1_3.w
//float _WindBaseStrength;
//float _WindBaseStrengthOffset;
//float _WindBaseStrengthPhase;
//float _WindBaseStrengthPhase2;
//float _WindBaseStrengthVariancePeriod;
//float _WindGustStrength;
//float _WindGustStrengthOffset;
//float _WindGustStrengthPhase;
//float _WindGustStrengthPhase2;
//float _WindGustStrengthVariancePeriod;
//float _WindGustInnerCosScale;
//float _WindFlutterStrength;
//float _WindFlutterGustStrength;
//float _WindFlutterGustStrengthOffset;
//float _WindFlutterGustStrengthScale;
//float _WindFlutterGustVariancePeriod;

float4x4 _WindData_2;
#define _WindData_2_0 _WindData_2[0]
#define _WindData_2_1 _WindData_2[1]
#define _WindData_2_2 _WindData_2[2]
#define _WindData_2_3 _WindData_2[3]
//float4 _WindData_2_0;
//float4 _WindData_2_1;
//float4 _WindData_2_2;
//float4 _WindData_2_3;
#define _WindTreeBaseStrength                 _WindData_2_0.x
#define _WindTreeBaseStrengthOffset			  _WindData_2_0.y
#define _WindTreeBaseStrengthPhase			  _WindData_2_0.z
#define _WindTreeBaseStrengthPhase2			  _WindData_2_0.w
#define _WindTreeBaseStrengthVariancePeriod	  _WindData_2_1.x
#define _WindTreeGustStrength				  _WindData_2_1.y
#define _WindTreeGustStrengthOffset			  _WindData_2_1.z
#define _WindTreeGustStrengthPhase			  _WindData_2_1.w
#define _WindTreeGustStrengthPhase2			  _WindData_2_2.x
#define _WindTreeGustStrengthVariancePeriod	  _WindData_2_2.y
#define _WindTreeGustInnerCosScale			  _WindData_2_2.z
#define _WindTreeFlutterStrength			  _WindData_2_2.w
#define _WindTreeFlutterGustStrength		  _WindData_2_3.x
#define _WindTreeFlutterGustStrengthOffset	  _WindData_2_3.y
#define _WindTreeFlutterGustStrengthScale	  _WindData_2_3.z
#define _WindTreeFlutterGustVariancePeriod	  _WindData_2_3.w
//float _WindTreeBaseStrength;
//float _WindTreeBaseStrengthOffset;
//float _WindTreeBaseStrengthPhase;
//float _WindTreeBaseStrengthPhase2;
//float _WindTreeBaseStrengthVariancePeriod;
//float _WindTreeGustStrength;
//float _WindTreeGustStrengthOffset;
//float _WindTreeGustStrengthPhase;
//float _WindTreeGustStrengthPhase2;
//float _WindTreeGustStrengthVariancePeriod;
//float _WindTreeGustInnerCosScale;
//float _WindTreeFlutterStrength;
//float _WindTreeFlutterGustStrength;
//float _WindTreeFlutterGustStrengthOffset;
//float _WindTreeFlutterGustStrengthScale;
//float _WindTreeFlutterGustVariancePeriod;

CBUFFER_END

// Shock waves (FoliageShockwave.cs). Each wave: data = (origin xyz, age in seconds),
// params = (strength, radius, speed, decay), hold.x = seconds a plant stays at its first lean (sustained
// fire; 0: none). Count is 0 when no wave is active.
CBUFFER_START(GlobalShockwaveParams)
float4 _ShockwaveData[4];
float4 _ShockwaveParams[4];
float4 _ShockwaveHold[4];
float _ShockwaveFrequency;
float _ShockwaveCount;
CBUFFER_END

// Foliage pushed aside by characters and vehicles (FoliageInteraction.cs). Each slot is a segment
// of the path walked: A = (start xyz, radius), B = (end xyz, strength already faded over time),
// params = (vertical reach, 0, 0, 0). A live interactor that stands still has A == B.
CBUFFER_START(GlobalFoliageInteraction)
float4 _FoliagePushA[16];
float4 _FoliagePushB[16];
float4 _FoliagePushParams[16];
float _FoliagePushCount;
CBUFFER_END
//

#define WIND_PI 3.1416f
#define WIND_PI2 6.2832f

float4 QuaternionFromAxisAngle(float3 axis, float angle) {
	float2 hsc;
	sincos(angle * 0.5f, hsc.x, hsc.y);
	return float4(axis * hsc.x, hsc.y);
}

float3 QuaternionRotatePoint(float3 pnt, float4 quat) {
	return pnt + 2.0 * cross(quat.xyz, cross(quat.xyz, pnt) + quat.w * pnt);
}

float3 QuaternionRotatePointAbout(float3 pnt, float3 abt, float4 quat) {
	return abt + QuaternionRotatePoint(pnt - abt, quat);
}

float3 QuaternionRotateVector(float3 vec, float4 quat) {
	return vec + 2.0 * cross(quat.xyz, cross(quat.xyz, vec) + quat.w * vec);
}

float UnpackFixedToSFloat(uint val, float range, uint bits, uint shift) {
	const uint BitMask = (1 << bits) - 1;
	val = (val >> shift) & BitMask;
	float fval = val / (float)BitMask;
	return (fval * 2.f - 1.f) * range;
}

float UnpackFixedToUFloat(uint val, float range, uint bits, uint shift) {
	const uint BitMask = (1 << bits) - 1;
	val = (val >> shift) & BitMask;
	float fval = val / (float)BitMask;
	return fval * range;
}

// Needs to match shader packing in baking tool
bool UnpackPivot0(uint3 packedData, inout float3 pivotPos0, inout float3 pivotFwd0) {
	if(packedData.y & 0xFFFF0000) {
		pivotPos0.x = UnpackFixedToSFloat(packedData.x, 8.f, 10, 22);
		pivotPos0.y = UnpackFixedToUFloat(packedData.x, 32.f, 12, 10);
		pivotPos0.z = UnpackFixedToSFloat(packedData.x, 8.f, 10, 0);
		pivotFwd0.x = UnpackFixedToSFloat(packedData.y, 1.f, 8, 24);
		pivotFwd0.z = UnpackFixedToSFloat(packedData.y, 1.f, 7, 17);
		pivotFwd0.y = sqrt(1.f - saturate(dot(pivotFwd0.xz, pivotFwd0.xz))) * (((packedData.y >> 16) & 1) ? 1.f : -1.f);
		pivotFwd0 = normalize(pivotFwd0);
		return true;
	}
	return false;
}

// Needs to match shader packing in baking tool
bool UnpackPivot1(uint3 packedData, inout float3 pivotPos1, inout float3 pivotFwd1) {
	if(packedData.y & 0x0000FFFF) {
		pivotFwd1.x = UnpackFixedToSFloat(packedData.y, 1.f, 8, 8);
		pivotFwd1.z = UnpackFixedToSFloat(packedData.y, 1.f, 7, 1);
		pivotFwd1.y = sqrt(1.f - saturate(dot(pivotFwd1.xz, pivotFwd1.xz))) * ((packedData.y & 1) ? 1.f : -1.f);
		pivotFwd1 = normalize(pivotFwd1);
		pivotPos1.x = UnpackFixedToSFloat(packedData.z, 8.f, 10, 22);
		pivotPos1.y = UnpackFixedToUFloat(packedData.z, 32.f, 12, 10);
		pivotPos1.z = UnpackFixedToSFloat(packedData.z, 8.f, 10, 0);
		return true;
	}
	return false;
}

void GetPivotData0_float(float3 pivotData, out float3 pivotPos, out float3 pivotFwd)
{
    uint3 packedData = asuint(pivotData);
    UnpackPivot0(packedData, pivotPos, pivotFwd);
}


void GetPivotData1_float(float3 pivotData, out float3 pivotPos, out float3 pivotFwd)
{
    uint3 packedData = asuint(pivotData);
    UnpackPivot1(packedData, pivotPos, pivotFwd);
}

// Rotation q2 first, then q1.
float4 QuaternionMultiply(float4 q1, float4 q2) {
	return float4(q1.w * q2.xyz + q2.w * q1.xyz + cross(q1.xyz, q2.xyz), q1.w * q2.w - dot(q1.xyz, q2.xyz));
}

// Horizontal sway vector at a pivot from all active shock waves. Its direction is away from the
// blast (it flips while the plant rebounds) and its length is a dimensionless amplitude, about 1
// for a strong sway. The front reaches a point after distance / speed, then the plant swings out
// and back as a damped oscillation. A wave with a hold keeps the plant at its first lean (a quarter
// period in) for the hold, then lets it swing back (FoliageShockwaves.PlantTime is the same mapping).
#ifndef BOTD_SHOCK_RESPONSE
#define BOTD_SHOCK_RESPONSE float3(1, 1, 1)
#endif

// held: the part of the sway from waves holding the plant at its lean right now (sustained fire),
// which should not make leaves rustle.
float3 GetShockwave(float3 pivot, out float3 held) {
	float3 sway = 0;
	held = 0;
	// Per material: amplitude, damping and frequency multipliers (grass is light and quick, trees heavy).
	float3 response = BOTD_SHOCK_RESPONSE;
	int count = (int)_ShockwaveCount;
	[loop] for (int i = 0; i < count; i++) {
		float4 data = _ShockwaveData[i];
		float4 prm = _ShockwaveParams[i];
		float3 delta = pivot - data.xyz;
		float dist = length(delta);
		float reach = saturate(1.f - dist / max(prm.y, 0.01f));
		float t = data.w - dist / max(prm.z, 0.01f);
		if (t <= 0.f || reach <= 0.f)
			continue;
		float omega = _ShockwaveFrequency * response.z;
		float hold = _ShockwaveHold[i].x;
		float peak = 1.5707963f / max(omega, 1e-3f);
		bool holding = hold > 0.f && t >= peak && t - hold <= peak;
		if (hold > 0.f && t >= peak)
			t = max(peak, t - hold);
		float3 flatDelta = float3(delta.x, 0, delta.z);
		float flatLen = length(flatDelta);
		float3 dir = flatLen > 1e-3f ? flatDelta / flatLen : float3(1, 0, 0);
		float3 one = dir * (prm.x * response.x * reach * reach * exp(-prm.w * response.y * t) * sin(omega * t));
		sway += one;
		if (holding)
			held += one;
	}
	return sway;
}

float3 GetShockwave(float3 pivot) {
	float3 held;
	return GetShockwave(pivot, held);
}

// Per material: how strongly the plant is pushed aside by interactors. 0 (the fallback, used by
// the old graph shaders) ignores them.
#ifndef BOTD_INTERACTION_RESPONSE
#define BOTD_INTERACTION_RESPONSE 0
#endif

// Where the push peaks, as a fraction of the radius, and how far from the path's centre line
// plants lean along the direction of travel instead of outward.
#define PUSH_PEAK      0.4f
#define PUSH_TRAMPLE   0.55f

// Lean vector at a pivot from the paths of nearby interactors; its length is the lean amount
// (1 = full lean). It is a continuous field, so a plant never flips while something walks over it:
//  - outward from the path, 0 on the centre line, peaking at PUSH_PEAK of the radius, 0 at the rim;
//  - along the direction of travel near the centre line (trampled grass points the way walked).
// Overlapping segments do not add up beyond the strongest one, so joints show no bumps.
float3 GetFoliagePush(float3 pivot) {
	float2 sum = 0;
	float strongest = 0;
	int count = (int)_FoliagePushCount;
	[loop] for (int i = 0; i < count; i++) {
		float4 a = _FoliagePushA[i];
		float4 b = _FoliagePushB[i];
		float reach = max(_FoliagePushParams[i].x, 0.01f);
		float radius = max(a.w, 0.01f);

		// Closest point on the segment, in XZ; height is interpolated along it.
		float2 ab = b.xz - a.xz;
		float segLen = length(ab);
		float t = segLen > 1e-4f ? saturate(dot(pivot.xz - a.xz, ab) / (segLen * segLen)) : 0.f;
		float3 closest = lerp(a.xyz, b.xyz, t);
		float2 delta = pivot.xz - closest.xz;
		float dist = length(delta);
		float s = dist / radius;
		if (s >= 1.f)
			continue;

		float vertical = saturate(1.f - (abs(pivot.y - closest.y) - reach) / reach);
		float weight = b.w * vertical;

		float2 outward = dist > 1e-4f ? delta / dist : 0;
		float outAmount = smoothstep(0.f, PUSH_PEAK, s) * (1.f - smoothstep(PUSH_PEAK, 1.f, s));
		// The travel direction fades in over the first quarter radius of a fresh segment.
		float2 along = segLen > 1e-4f ? ab / segLen : 0;
		float alongAmount = (1.f - smoothstep(0.f, PUSH_TRAMPLE, s)) * saturate(segLen / (0.25f * radius));

		float2 v = (outward * outAmount + along * alongAmount) * weight;
		sum += v;
		strongest = max(strongest, length(v));
	}
	float len = length(sum);
	if (len > strongest)
		sum *= strongest / len;
	return float3(sum.x, 0, sum.y);
}

// Tilt for the push: proportional to the lean amount (no soft saturation), at most maxAngle.
float4 FoliagePushQuat(float3 push, float3 fwd, float maxAngle) {
	float mag = length(push);
	float3 axis = cross(fwd, push / max(mag, 1e-4f));
	float axisLen = length(axis);
	if (mag < 1e-4f || axisLen < 1e-4f)
		return float4(0, 0, 0, 1);
	return QuaternionFromAxisAngle(axis / axisLen, maxAngle * saturate(mag) * axisLen);
}

// How far the sway tilts a part of the plant. Full-strength sway reaches about maxAngle (radians)
// and very large sways saturate softly.
float4 ShockwaveQuat(float3 sway, float3 fwd, float maxAngle) {
	float mag = length(sway);
	float3 axis = cross(fwd, sway / max(mag, 1e-4f));
	float axisLen = length(axis);
	if (mag < 1e-4f || axisLen < 1e-4f)
		return float4(0, 0, 0, 1);
	float angle = maxAngle * mag / (1.f + 0.35f * mag) * axisLen;
	return QuaternionFromAxisAngle(axis / axisLen, angle);
}

// Leaves rustle harder while a wave passes.
float ShockwaveFlutterBoost(float3 sway) {
	return 1.f + 3.f * saturate(length(sway) * 0.7f);
}

// The same for a sway of which held is pressed and still (sustained fire): only the moving rest
// rustles the leaves, and a plant pressed down rustles less, like one pushed aside.
float ShockwaveFlutterBoost(float3 sway, float3 held) {
	return ShockwaveFlutterBoost(sway - held) * (1.f - 0.6f * saturate(length(held) * 0.7f));
}

// Maximum tilt per level (radians) at sway 1.
#define SHOCK_ANGLE_TRUNK  0.32f
#define SHOCK_ANGLE_LV0    0.60f
#define SHOCK_ANGLE_LV1    0.80f
#define SHOCK_ANGLE_SINGLE 0.90f
// Maximum tilt (radians) of a fully pushed plant, before the per-vertex distance scale.
#define PUSH_ANGLE_SINGLE  2.0f

float3 GetWindDirection(float3 worldPivot) {
    return normalize(_WindDirection + frac(float3(worldPivot.x, 0, worldPivot.z)) * 0.2f - 0.1f);
}

float3 GetBaseGustWind(float3 worldPivot, float3 worldFwd, float time, float timeNudge) {
    float objectBasePhase = dot(worldPivot + worldFwd, _WindBaseStrengthPhase) + dot(worldPivot + worldFwd, _WindDirectionStable) * -_WindBaseStrengthPhase2;
    float objectGustPhase = dot(worldPivot + worldFwd, _WindGustStrengthPhase) + dot(worldPivot + worldFwd, _WindDirectionStable) * -_WindGustStrengthPhase2;

    float windBaseCosInner = WIND_PI2 * (time + timeNudge + objectBasePhase) / _WindBaseStrengthVariancePeriod;
    float windBase = (cos(windBaseCosInner) * 0.5f + _WindBaseStrengthOffset) * _WindBaseStrength;
    float windGustCosInner = WIND_PI2 * (time + timeNudge + objectGustPhase) / _WindGustStrengthVariancePeriod;
    float windGust = (cos(windGustCosInner + cos(windGustCosInner * _WindGustInnerCosScale)) * 0.5f + _WindGustStrengthOffset) * _WindGustStrength;

	return float3(windBase, windGust, windBase + windGust);
}

float3 GetTreeBaseGustWind(float3 worldPivot, float time, float timeNudge) {
    float objectBasePhase = dot(worldPivot, _WindTreeBaseStrengthPhase) + dot(worldPivot, _WindDirectionStable) * -_WindTreeBaseStrengthPhase2;
    float objectGustPhase = dot(worldPivot, _WindTreeGustStrengthPhase) + dot(worldPivot, _WindDirectionStable) * -_WindTreeGustStrengthPhase2;

    float windBaseCosInner = WIND_PI2 * (time + timeNudge + objectBasePhase) / _WindTreeBaseStrengthVariancePeriod;
    float windBase = (cos(windBaseCosInner) * 0.5f + _WindTreeBaseStrengthOffset) * _WindTreeBaseStrength;
    float windGustCosInner = WIND_PI2 * (time + timeNudge + objectGustPhase) / _WindTreeGustStrengthVariancePeriod;
    float windGust = (cos(windGustCosInner + cos(windGustCosInner * _WindTreeGustInnerCosScale)) * 0.5f + _WindTreeGustStrengthOffset) * _WindTreeGustStrength;

	return float3(windBase, windGust, windBase + windGust);
}

#if defined(_ANIM_HIERARCHY_PIVOT)
void AnimateVegetationHierarchyPivot(float3 worldPos, float3 worldNrm, float3 pivotData, float3 pivotColor, float3 objectRoot, float time, float timeNudge, out float3 worldPosOut, out float3 worldNrmOut) {

	uint3 packedData = asuint(pivotData);
	float3 pivotPos0, pivotPos1, pivotFwd0, pivotFwd1;
	bool pivotEnabled0 = UnpackPivot0(packedData, pivotPos0, pivotFwd0);
	bool pivotEnabled1 = UnpackPivot1(packedData, pivotPos1, pivotFwd1);

    float lvBRelativeObjectScale = mul(GetObjectToWorldMatrix(), float4(0, _WindRangeLvlB, 0, 0)).y;

	float3 windFwd = GetWindDirection(objectRoot);
	float3 lvBBaseGustWind = GetTreeBaseGustWind(objectRoot, time, timeNudge);

    float3 lvBPos = objectRoot;
	float3 lvBFwd = float3(0, 1, 0); //TODO: grab from rotation matrix

	float lvBElasticity = _WindElasticityLvlB;
	float lvBDistScale = saturate((worldPos.y - objectRoot.y) / lvBRelativeObjectScale);
	lvBElasticity *= lvBDistScale;

	float lvBWindRotAngle = lvBBaseGustWind.x * lvBElasticity;
	lvBWindRotAngle = log2(1.f + abs(lvBWindRotAngle)) * sign(lvBWindRotAngle);

	float3 lvBWindAxis = cross(lvBFwd, windFwd);
	float4 lvBWindQuat = QuaternionFromAxisAngle(lvBWindAxis, lvBWindRotAngle);
	lvBWindQuat = QuaternionMultiply(ShockwaveQuat(GetShockwave(lvBPos), lvBFwd, SHOCK_ANGLE_TRUNK * lvBDistScale), lvBWindQuat);

    worldPosOut = QuaternionRotatePointAbout(worldPos, lvBPos, lvBWindQuat);
	worldNrmOut = QuaternionRotateVector(worldNrm, lvBWindQuat);

#if 1
    if (pivotEnabled0)
    {
        float3 lv0Pos = GetAbsolutePositionWS(mul(GetObjectToWorldMatrix(), float4(pivotPos0, 1))).xyz;
		float3 lv0PosStatic = lv0Pos;
        float3 lv0Fwd = normalize(mul(GetObjectToWorldMatrix(), pivotFwd0));
		lv0Pos = QuaternionRotatePointAbout(lv0Pos, lvBPos, lvBWindQuat);
		lv0Fwd = QuaternionRotateVector(lv0Fwd, lvBWindQuat);

		float3 lv0BaseGustWind = GetTreeBaseGustWind(lv0PosStatic, time, timeNudge);

		float lv0Elasticity = _WindElasticityLvl0;
        float lv0DistScale = saturate(length(worldPosOut - lv0Pos) / mul(GetObjectToWorldMatrix(), float4(0, _WindRangeLvl0, 0, 0)).y);
		lv0Elasticity *= lv0DistScale * lvBDistScale;
		float lv0WindRotAngle = lv0BaseGustWind.z * lv0Elasticity;

		lv0Fwd.y *= lv0BaseGustWind.y * lvBDistScale;
		lv0Fwd = normalize(lv0Fwd);

		float3 lv0WindAxis = cross(windFwd, lv0Fwd);
		float3 lv0WindRight = cross(windFwd, lv0WindAxis);

		float lv0PerpendicularFactor = dot(lv0Fwd, lv0WindRight);
		float lv0AngleFactor = lv0PerpendicularFactor * lv0PerpendicularFactor;
		lv0AngleFactor *= sign(lv0PerpendicularFactor);

		lv0WindRotAngle *= lv0AngleFactor;

		float4 lv0WindQuat = QuaternionFromAxisAngle(lv0WindAxis, lv0WindRotAngle);
		lv0WindQuat = QuaternionMultiply(ShockwaveQuat(GetShockwave(lv0PosStatic), lv0Fwd, SHOCK_ANGLE_LV0 * lv0DistScale * lvBDistScale), lv0WindQuat);

        worldPosOut = QuaternionRotatePointAbout(worldPosOut, lv0Pos, lv0WindQuat);
		worldNrmOut = QuaternionRotateVector(worldNrmOut, lv0WindQuat);

#if 1
        if (pivotEnabled1)
        {
            float3 lv1Pos = GetAbsolutePositionWS(mul(GetObjectToWorldMatrix(), float4(pivotPos1, 1))).xyz;
			float3 lv1PosStatic = lv1Pos;
            float3 lv1Fwd = normalize(mul(GetObjectToWorldMatrix(), pivotFwd1));
			lv1Pos = QuaternionRotatePointAbout(lv1Pos, lvBPos, lvBWindQuat);
			lv1Pos = QuaternionRotatePointAbout(lv1Pos, lv0Pos, lv0WindQuat);
			lv1Fwd = QuaternionRotateVector(lv1Fwd, lvBWindQuat);
			lv1Fwd = QuaternionRotateVector(lv1Fwd, lv0WindQuat);

			float3 lv1BaseGustWind = GetTreeBaseGustWind(lv1PosStatic, time, timeNudge);

			float lv1Elasticity = _WindElasticityLvl1;
            float lv1DistScale = saturate(length(worldPosOut - lv1Pos) / mul(GetObjectToWorldMatrix(), float4(0, _WindRangeLvl1, 0, 0)).y);
			lv1Elasticity *= lv1DistScale * lvBDistScale;

			float vertexFlutterPhase = dot(worldPosOut, _WindFlutterPhase);
			float windFlutterCos = cos(WIND_PI2 * (time + timeNudge + vertexFlutterPhase) / (_WindTreeFlutterGustVariancePeriod * _WindFlutterPeriodScale));
			float3 lv1Held;
			float3 lv1Shock = GetShockwave(lv1PosStatic, lv1Held);
			float windFlutterStrength = lv1Elasticity * _WindFlutterElasticity * _WindFlutterScale * (_WindTreeFlutterStrength + saturate((max(0.f, lv0BaseGustWind.z) - _WindTreeFlutterGustStrengthOffset) / _WindTreeFlutterGustStrengthScale) * _WindTreeFlutterGustStrength);
			windFlutterStrength *= ShockwaveFlutterBoost(lv1Shock, lv1Held);

			float3 lv1WindAxis = cross(windFwd, lv1Fwd);
			worldPosOut += lv1WindAxis * windFlutterCos * windFlutterStrength;

			float lv1WindRotAngle = lv1BaseGustWind.z * lv1Elasticity * lv0DistScale;
			float4 lv1WindQuat = QuaternionFromAxisAngle(lv0WindAxis, lv1WindRotAngle);
			lv1WindQuat = QuaternionMultiply(ShockwaveQuat(lv1Shock, lv1Fwd, SHOCK_ANGLE_LV1 * lv1DistScale * lvBDistScale), lv1WindQuat);

            worldPosOut = QuaternionRotatePointAbout(worldPosOut, lv1Pos, lv1WindQuat);
            worldNrmOut = QuaternionRotateVector(worldNrmOut, lv1WindQuat);
        }
#endif
	}
#endif
}
#endif//defined(USE_VEGETATION_ANIM) && defined(_ANIM_HIERARCHY_PIVOT)

#if (defined(_ANIM_SINGLE_PIVOT_COLOR) || defined(_ANIM_PROCEDURAL_BRANCH))
void AnimateVegetationSinglePivot(float3 worldPos, float3 worldNrm, float3 worldElementPivot, float3 worldElementPivotFwd, float3 pivotColor, float time, float timeNudge, out float3 worldPosOut, out float3 worldNrmOut) {
	float relativeObjectScale = length(worldElementPivotFwd);
	worldElementPivotFwd /= relativeObjectScale;

	float3 windFwd = GetWindDirection(worldElementPivot);
	float3 baseGustWind = GetBaseGustWind(worldElementPivot, worldElementPivotFwd, time, timeNudge);

	float windGust = baseGustWind.y;
	float windMain = baseGustWind.z;
	
	float distScale = pivotColor.r;
	distScale *= saturate(length(worldElementPivot - worldPos) / (_WindRangeLvlB * relativeObjectScale));

	float elasticity = distScale * _WindElasticityLvlB;
	float windRotAngle = windMain * elasticity;
	windRotAngle = log2(1.f + abs(windRotAngle)) * sign(windRotAngle);

	float3 windAxis = cross(windFwd, worldElementPivotFwd);
	float3 windRight = cross(windFwd, windAxis);

	float vertexFlutterPhase = dot(worldPos, _WindFlutterPhase / relativeObjectScale);
    	float windFlutterCos = cos(WIND_PI2 * (time + timeNudge + vertexFlutterPhase) / (_WindFlutterGustVariancePeriod * _WindFlutterPeriodScale));
    	float3 shockHeld;
    	float3 shock = GetShockwave(worldElementPivot, shockHeld);
    	float3 push = GetFoliagePush(worldElementPivot) * BOTD_INTERACTION_RESPONSE;
    	float windFlutterStrength = distScale * _WindFlutterElasticity * _WindFlutterScale * (_WindFlutterStrength + saturate((max(0.f, windGust) - _WindFlutterGustStrengthOffset) / _WindFlutterGustStrengthScale) * _WindFlutterGustStrength);
    	// A passing wave makes leaves rustle harder; a plant held down by a push or by sustained fire rustles less.
    	windFlutterStrength *= ShockwaveFlutterBoost(shock, shockHeld) * (1.f - 0.6f * saturate(length(push)));
    	worldPos += windAxis * windFlutterCos * windFlutterStrength * relativeObjectScale;

	float perpendicularFactor = dot(worldElementPivotFwd, windRight);
	float angleFactor = saturate(perpendicularFactor * perpendicularFactor + 0.2f);
	angleFactor *= sign(perpendicularFactor);

	windRotAngle *= angleFactor;

	float4 windQuat = QuaternionFromAxisAngle(windAxis, windRotAngle);
	windQuat = QuaternionMultiply(ShockwaveQuat(shock, worldElementPivotFwd, SHOCK_ANGLE_SINGLE * distScale), windQuat);
	windQuat = QuaternionMultiply(FoliagePushQuat(push, worldElementPivotFwd, PUSH_ANGLE_SINGLE * distScale), windQuat);

    worldPosOut = QuaternionRotatePointAbout(worldPos.xyz, worldElementPivot, windQuat);
    worldNrmOut = QuaternionRotateVector(worldNrm, windQuat);
}

void AnimateVegetationSinglePivot(float3 worldPos, float3 worldNrm, float3 pivotData, float3 pivotColor, float time, float timeNudge, out float3 worldPosOut, out float3 worldNrmOut)
{
    uint3 packedData = asuint(pivotData);
    float3 pivotPos, pivotFwd;
    UnpackPivot0(packedData, pivotPos, pivotFwd);

    float3 worldElementPivot = GetAbsolutePositionWS(mul(GetObjectToWorldMatrix(), float4(pivotPos, 1)).xyz);
    float3 worldElementPivotFwd = mul((float3x3) GetObjectToWorldMatrix(), pivotFwd);

    AnimateVegetationSinglePivot(worldPos, worldNrm, worldElementPivot, worldElementPivotFwd, pivotColor, time, timeNudge, worldPosOut, worldNrmOut);
}
#endif//(defined(_ANIM_SINGLE_PIVOT_COLOR) || defined(_ANIM_PROCEDURAL_BRANCH))

#if defined(_ANIM_PROCEDURAL_BRANCH)
// Basic procedural branch sway (for tiny things): translate to single pivot
void AnimateVegetationProceduralBranch(float3 worldPos, float3 worldNrm, float3 pivotColor, float3 objectRoot, float time, float timeNudge, out float3 worldPosOut, out float3 worldNrmOut) {
	float3 worldElementPivot = _WindFakeSingleObjectPivot ? objectRoot : float3(worldPos.x, objectRoot.y, worldPos.z);
    float3 worldElementPivotFwd = length(mul((float3x3) GetObjectToWorldMatrix(), float3(1, 1, 1)) / 1.42f) * float3(0, 1, 0);

    AnimateVegetationSinglePivot(worldPos, worldNrm, worldElementPivot, worldElementPivotFwd, pivotColor, time, timeNudge, worldPosOut, worldNrmOut);
}
#endif//defined(_ANIM_PROCEDURAL_BRANCH)

void AnimateNone(float3 worldPos, float3 worldNrm, out float3 worldPosOut, out float3 worldNrmOut)
{
    worldPosOut = worldPos;
    worldNrmOut = worldNrm;
}

#if defined(_ANIM_SINGLE_PIVOT_COLOR)
	#define APPLY_VEGETATION_ANIM_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, worldPosOut, worldNrmOut) { AnimateVegetationSinglePivot(worldPos, normalWorld, pivotData, pivotColor, time, 0, worldPosOut, worldNrmOut); }
#elif defined(_ANIM_HIERARCHY_PIVOT)
	#define APPLY_VEGETATION_ANIM_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, worldPosOut, worldNrmOut) { AnimateVegetationHierarchyPivot(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, 0, worldPosOut, worldNrmOut); }
#elif defined(_ANIM_PROCEDURAL_BRANCH)
	#define APPLY_VEGETATION_ANIM_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, worldPosOut, worldNrmOut) { AnimateVegetationProceduralBranch(worldPos, normalWorld, pivotColor, objectRoot, time, 0, worldPosOut, worldNrmOut); }
#else
	#define APPLY_VEGETATION_ANIM_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, worldPosOut, worldNrmOut) { AnimateNone(worldPos, normalWorld, worldPosOut, worldNrmOut); }
#endif

#if defined(_ANIM_SINGLE_PIVOT_COLOR)
	#define APPLY_VEGETATION_ANIM_TIMENUDGE_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, timeNudge, worldPosOut, worldNrmOut) { AnimateVegetationSinglePivot(worldPos, normalWorld, pivotData, pivotColor, time, timeNudge, worldPosOut, worldNrmOut); }
#elif defined(_ANIM_HIERARCHY_PIVOT)
	#define APPLY_VEGETATION_ANIM_TIMENUDGE_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, timeNudge, worldPosOut, worldNrmOut) { AnimateVegetationHierarchyPivot(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, timeNudge, worldPosOut, worldNrmOut); }
#elif defined(_ANIM_PROCEDURAL_BRANCH)																			
	#define APPLY_VEGETATION_ANIM_TIMENUDGE_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, timeNudge, worldPosOut, worldNrmOut) { AnimateVegetationProceduralBranch(worldPos, normalWorld, pivotColor, objectRoot, time, timeNudge, worldPosOut, worldNrmOut); }
#else																											
	#define APPLY_VEGETATION_ANIM_TIMENUDGE_float(worldPos, normalWorld, pivotData, pivotColor, objectRoot, time, timeNudge, worldPosOut, worldNrmOut) { AnimateNone(worldPos, normalWorld, worldPosOut, worldNrmOut); }
#endif

#endif //FILE_FOREST_VTXANIM_SHARED2
