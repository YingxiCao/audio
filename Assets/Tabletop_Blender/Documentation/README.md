# Tabletop Blender — Unity URP

One static kitchen appliance. Tested target: Unity 6000.6.1f1, URP 17.6.0, Windows Editor.

Drag Prefabs/Tabletop_Blender.prefab into a scene. Scenes/Demo.unity shows the material setup. If needed, assign Settings/BlenderPipeline.asset in Graphics and Quality; existing URP projects may retain their own URP pipeline.

The prefab contains 25 component meshes, 11,984 triangles and nine URP/Lit materials. Root transform is identity and pivot is at floor centre. Unity axes: Y up, front +Z. Size X/Y/Z: 0.1858 / 0.4000 / 0.1460 metres. One conservative enclosing BoxCollider blocks the handle opening and jug interior. No rig, animations, LOD variants, custom shaders or gameplay scripts.

Four 2048 x 2048 textures: Body_BaseColor and Glass_BaseColorOpacity are sRGB. Body_MetallicSmoothness and Glass_MetallicSmoothness are linear, R=Metallic and Alpha=1-Roughness. Select Metallic Alpha for URP/Lit smoothness and multiplier 1. Glass uses alpha blending rather than physical refraction. Glass_BaseColorOpacity contains approximately 0.18 clear opacity and opaque printing. There is no normal map or AO texture.

The additional demo-floor material and geometry are scene support, not extra advertised models. Local validation does not guarantee store approval. Built-in, HDRP, mobile and other engine versions are not claimed. Initial geometry and textures were made using AI-assisted Blender Python; the publisher subsequently adjusted the handle mount and lid lip in Blender.
