// Adapted from anzy03/Curved-World-Shader---Unity (MIT, Arnav Sanghavi 2021).
// Original source and license: ../ThirdParty/CurvedWorld/
#ifndef PROJECTZ_CURVED_WORLD_DEFORMATION_INCLUDED
#define PROJECTZ_CURVED_WORLD_DEFORMATION_INCLUDED
float4 _ProjectZCurveOrigin;
float _ProjectZCurveStrength;
float4 _ProjectZPreviousCurveOrigin;
float _ProjectZPreviousCurveStrength;
float3 ProjectZBendWorld(float3 positionWS)
{
    float2 delta = positionWS.xz - _ProjectZCurveOrigin.xz;
    positionWS.y -= dot(delta, delta) * _ProjectZCurveStrength;
    return positionWS;
}
float3 ProjectZBendPreviousWorld(float3 positionWS)
{
    float2 delta = positionWS.xz - _ProjectZPreviousCurveOrigin.xz;
    positionWS.y -= dot(delta, delta) * _ProjectZPreviousCurveStrength;
    return positionWS;
}
float3 ProjectZBendPositionOS(float3 positionOS)
{
    return TransformWorldToObject(ProjectZBendWorld(TransformObjectToWorld(positionOS)));
}
void ProjectZBendVertex(inout float4 positionOS, inout float3 normalOS)
{
    float3 world = TransformObjectToWorld(positionOS.xyz);
    float2 gradient = -2.0 * _ProjectZCurveStrength * (world.xz - _ProjectZCurveOrigin.xz);
    float3 normalWS = TransformObjectToWorldNormal(normalOS);
    // Inverse-transpose Jacobian of y' = y - k * (dx^2 + dz^2).
    normalWS.xz -= gradient * normalWS.y;
    normalOS = TransformWorldToObjectNormal(normalize(normalWS));
    positionOS.xyz = TransformWorldToObject(ProjectZBendWorld(world));
}
void ProjectZBendVertex(inout float4 positionOS, inout float3 normalOS, inout float4 tangentOS)
{
    float3 world = TransformObjectToWorld(positionOS.xyz);
    float2 gradient = -2.0 * _ProjectZCurveStrength * (world.xz - _ProjectZCurveOrigin.xz);
    float3 tangentWS = TransformObjectToWorldDir(tangentOS.xyz);
    tangentWS.y += dot(gradient, tangentWS.xz);
    tangentOS.xyz = TransformWorldToObjectDir(normalize(tangentWS));
    ProjectZBendVertex(positionOS, normalOS);
}
#endif
