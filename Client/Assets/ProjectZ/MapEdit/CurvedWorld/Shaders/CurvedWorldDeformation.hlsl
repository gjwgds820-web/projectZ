// Adapted from anzy03/Curved-World-Shader---Unity (MIT, Arnav Sanghavi 2021).
// Original source and license: ../ThirdParty/CurvedWorld/
// ProjectZ bends only along the camera's horizontal forward axis.
#ifndef PROJECTZ_CURVED_WORLD_DEFORMATION_INCLUDED
#define PROJECTZ_CURVED_WORLD_DEFORMATION_INCLUDED
float4 _ProjectZCurveOrigin;
float4 _ProjectZCurveDirection;
float _ProjectZCurveStrength;
float4 _ProjectZPreviousCurveOrigin;
float4 _ProjectZPreviousCurveDirection;
float _ProjectZPreviousCurveStrength;

float3 ProjectZBendWorld(float3 positionWS)
{
    float depth = dot(positionWS.xz - _ProjectZCurveOrigin.xz, _ProjectZCurveDirection.xz);
    positionWS.y -= depth * depth * _ProjectZCurveStrength;
    return positionWS;
}
float3 ProjectZBendPreviousWorld(float3 positionWS)
{
    float depth = dot(positionWS.xz - _ProjectZPreviousCurveOrigin.xz, _ProjectZPreviousCurveDirection.xz);
    positionWS.y -= depth * depth * _ProjectZPreviousCurveStrength;
    return positionWS;
}
float3 ProjectZBendPositionOS(float3 positionOS)
{
    return TransformWorldToObject(ProjectZBendWorld(TransformObjectToWorld(positionOS)));
}
float2 ProjectZBendGradient(float3 positionWS)
{
    float depth = dot(positionWS.xz - _ProjectZCurveOrigin.xz, _ProjectZCurveDirection.xz);
    return -2.0 * _ProjectZCurveStrength * depth * _ProjectZCurveDirection.xz;
}
void ProjectZBendVertex(inout float4 positionOS, inout float3 normalOS)
{
    float3 world = TransformObjectToWorld(positionOS.xyz);
    float2 gradient = ProjectZBendGradient(world);
    float3 normalWS = TransformObjectToWorldNormal(normalOS);
    // Inverse-transpose Jacobian of y' = y - k * forwardDepth^2.
    normalWS.xz -= gradient * normalWS.y;
    normalOS = TransformWorldToObjectNormal(normalize(normalWS));
    positionOS.xyz = TransformWorldToObject(ProjectZBendWorld(world));
}
void ProjectZBendVertex(inout float4 positionOS, inout float3 normalOS, inout float4 tangentOS)
{
    float3 world = TransformObjectToWorld(positionOS.xyz);
    float2 gradient = ProjectZBendGradient(world);
    float3 tangentWS = TransformObjectToWorldDir(tangentOS.xyz);
    tangentWS.y += dot(gradient, tangentWS.xz);
    tangentOS.xyz = TransformWorldToObjectDir(normalize(tangentWS));
    ProjectZBendVertex(positionOS, normalOS);
}
#endif
