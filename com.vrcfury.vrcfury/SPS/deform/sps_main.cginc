#ifndef SPS_INC_MAIN
#define SPS_INC_MAIN

#ifdef SHADER_TARGET_SURFACE_ANALYSIS
void sps_apply(inout SpsInputs o){}
#else

#include "sps_globals.cginc"
#include "sps_path.cginc"
#include "sps_utils.cginc"
#include "sps_bake.cginc"
#include "sps_control_points.cginc"
#include "sps_curve.cginc"

// SPS Penetration Shader
void sps_apply_real(
	#ifdef SPS_VANILLA_STRUCT_EXISTS
	inout SPS_VANILLA_VERT_PARAM_TYPE input,
	#endif
	inout SPS_STRUCT_POSITION_TYPE vertex,
	inout SPS_STRUCT_NORMAL_TYPE normal,
	inout SPS_STRUCT_TANGENT_TYPE tangent,
	uint vertexId
) {
	if (!sps_to_bool(_SPS_Enabled) || !sps_to_bool(_SPS_ObjectEnabled)) return;
	if (!sps_has_possible_entrance()) return;
	const float3 origVertex = vertex.xyz;
	const float3 origNormal = normal.xyz;
	const float3 origTangent = tangent.xyz;
	float3 bakedVertex;
	float3 bakedNormal;
	float3 bakedTangent;
	float active;
	SpsGetBakedPosition(vertexId, bakedVertex, bakedNormal, bakedTangent, active);

	if (active == 0) return;

	SpsDeformPathInfo path;
	if (!sps_try_get_path(path)) return;
	bakedVertex *= path.bakeScale;
	bakedNormal *= path.bakeScale;
	bakedTangent *= path.bakeScale;

	#ifdef SPS_MODIFY_BAKE
		#ifndef SPS_VANILLA_STRUCT_EXISTS
			#error SPS_MODIFY_BAKE requires a vertex function with a struct input
		#endif

		float3 bakedWorldOrigin = sps_path_worlds[0];
		float3 bakedWorldForward = sps_normalize(sps_path_forwards[0]);
		float3 bakedWorldUp = sps_nearest_normal(bakedWorldForward, path.plugUp);
		float3 bakedWorldRight = sps_normalize(cross(bakedWorldUp, bakedWorldForward));

		float socketDist = 0;
		float3 stop1Pos = sps_path_worlds[1];
		float3 stop1Forward = sps_path_forwards[1];
		if (!sps_is_zero(stop1Forward)) {
			socketDist = length(stop1Pos - bakedWorldOrigin);
		}

		#ifdef SPS_VANILLA_STRUCT_POSITION_NAME
			float3 bakedWorldVertex = bakedWorldOrigin + bakedWorldRight * bakedVertex.x + bakedWorldUp * bakedVertex.y + bakedWorldForward * bakedVertex.z;
			bakedWorldVertex = sps_toLocal(bakedWorldVertex);
			input.SPS_VANILLA_STRUCT_POSITION_NAME.xyz = bakedWorldVertex;
		#endif
		#ifdef SPS_VANILLA_STRUCT_NORMAL_NAME
			float3 bakedWorldNormal = bakedWorldRight * bakedNormal.x + bakedWorldUp * bakedNormal.y + bakedWorldForward * bakedNormal.z;
			bakedWorldNormal = sps_direction_toLocal(bakedWorldNormal);
			input.SPS_VANILLA_STRUCT_NORMAL_NAME.xyz = bakedWorldNormal;
		#endif
		#ifdef SPS_VANILLA_STRUCT_TANGENT_NAME
			float3 bakedWorldTangent = bakedWorldRight * bakedTangent.x + bakedWorldUp * bakedTangent.y + bakedWorldForward * bakedTangent.z;
			bakedWorldTangent = sps_direction_toLocal(bakedWorldTangent);
			input.SPS_VANILLA_STRUCT_TANGENT_NAME.xyz = bakedWorldTangent;
		#endif

		SPS_MODIFY_BAKE(
			input,
			socketDist,
			path.worldLength
#ifdef SPS_MODIFY_BAKE_INCLUDE_SOCKET_WORLD
			,stop1Pos
#endif
#ifdef SPS_MODIFY_BAKE_INCLUDE_SOCKET_FORWARD
			,stop1Forward
#endif
#ifdef SPS_MODIFY_BAKE_INCLUDE_SOCKET_UP
			,path.firstSocketUp
#endif
		);

		#ifdef SPS_VANILLA_STRUCT_POSITION_NAME
			bakedWorldVertex = input.SPS_VANILLA_STRUCT_POSITION_NAME.xyz;
			bakedWorldVertex = sps_toWorld(bakedWorldVertex);
			float3 modifiedWorldVertex = bakedWorldVertex - bakedWorldOrigin;
			bakedVertex = float3(
				dot(modifiedWorldVertex, bakedWorldRight),
				dot(modifiedWorldVertex, bakedWorldUp),
				dot(modifiedWorldVertex, bakedWorldForward)
			);
		#endif
		#ifdef SPS_VANILLA_STRUCT_NORMAL_NAME
			bakedWorldNormal = input.SPS_VANILLA_STRUCT_NORMAL_NAME.xyz;
			bakedWorldNormal = sps_direction_toWorld(bakedWorldNormal);
			bakedNormal = float3(
				dot(bakedWorldNormal, bakedWorldRight),
				dot(bakedWorldNormal, bakedWorldUp),
				dot(bakedWorldNormal, bakedWorldForward)
			);
		#endif
		#ifdef SPS_VANILLA_STRUCT_TANGENT_NAME
			bakedWorldTangent = input.SPS_VANILLA_STRUCT_TANGENT_NAME.xyz;
			bakedWorldTangent = sps_direction_toWorld(bakedWorldTangent);
			bakedTangent = float3(
				dot(bakedWorldTangent, bakedWorldRight),
				dot(bakedWorldTangent, bakedWorldUp),
				dot(bakedWorldTangent, bakedWorldForward)
			);
		#endif
	#endif

	float deformationWeight;
	float radiusMult = 1;
	float3 sampledWorldPos;
	float3 sampledWorldForward;
	float3 sampledWorldUp;
	float pathDistance = max(bakedVertex.z, 0);
	sps_deform_walk_chain(
		path,
		pathDistance,
		deformationWeight,
		radiusMult,
		sampledWorldPos,
		sampledWorldForward,
		sampledWorldUp
	);
	float blendWeight = deformationWeight * active;
	float3 sampledWorldRight = cross(sampledWorldUp, sampledWorldForward);

	float3 deformedWorldVertex = sampledWorldPos + sampledWorldRight * bakedVertex.x * radiusMult + sampledWorldUp * bakedVertex.y * radiusMult;
	// ForwardBase and ForwardAdd must agree on depth. Reordering deformation math
	// between passes can make patches of the mesh fail the point light's depth test.
	precise float3 deformedVertex = lerp(origVertex, sps_toLocal(deformedWorldVertex), blendWeight);
	vertex.xyz = deformedVertex;
	if (!sps_is_zero(bakedNormal)) {
		float3 deformedWorldNormal = sampledWorldRight * bakedNormal.x + sampledWorldUp * bakedNormal.y + sampledWorldForward * bakedNormal.z;
		normal.xyz = lerp(origNormal, sps_direction_toLocal(deformedWorldNormal), blendWeight);
	}
	if (!sps_is_zero(bakedTangent)) {
		float3 deformedWorldTangent = sampledWorldRight * bakedTangent.x + sampledWorldUp * bakedTangent.y + sampledWorldForward * bakedTangent.z;
		tangent.xyz = lerp(origTangent, sps_direction_toLocal(deformedWorldTangent), blendWeight);
	}
}

void sps_apply(inout SpsInputs o) {

	#if defined(UNITY_PASS_SHADOWCASTER)
		float spsNan = asfloat(0x7fc00000);
		if (all(unity_LightShadowBias == 0)) {
			if (sps_to_bool(_SPS_DisableDepth)) {
				o.SPS_STRUCT_POSITION_NAME.xyz = float3(spsNan, spsNan, spsNan);
				return;
			}
		} else {
			if (sps_to_bool(_SPS_DisableShadows)) {
				o.SPS_STRUCT_POSITION_NAME.xyz = float3(spsNan, spsNan, spsNan);
				return;
			}
		}
	#endif
	#ifdef SPS_VANILLA_STRUCT_EXISTS
		SPS_VANILLA_VERT_PARAM_TYPE input = (SPS_VANILLA_VERT_PARAM_TYPE)o;
	#endif
	sps_apply_real(
		#ifdef SPS_VANILLA_STRUCT_EXISTS
		input,
		#endif
		o.SPS_STRUCT_POSITION_NAME,
		o.SPS_STRUCT_NORMAL_NAME,
		o.SPS_STRUCT_TANGENT_NAME,
		o.SPS_STRUCT_SV_VertexID_NAME
	);

}

#endif

#endif
