Shader "GoldOnRails/Grayscale" {
 Properties { _Color ("Color", Color) = (1,1,1,1) _MainTex ("Texture", 2D) = "white" {} _Unlit ("Unlit", Float) = 0 _Cutoff ("Cutoff", Float) = 0 }
 SubShader {
 Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
 Cull Off
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _MainTex;
 float4 _Color;
 float _Unlit, _Cutoff;
 struct v2f { float4 position:SV_POSITION; float2 uv:TEXCOORD0; float3 normal:TEXCOORD1; };
 v2f vert(appdata_base input) {
   v2f o; o.position=UnityObjectToClipPos(input.vertex); o.uv=input.texcoord; o.normal=UnityObjectToWorldNormal(input.normal); return o;
 }
 fixed4 frag(v2f input):SV_Target {
   fixed4 color=tex2D(_MainTex,input.uv)*_Color; clip(color.a-_Cutoff);
   float lighting=.42+.47*saturate(dot(normalize(input.normal),normalize(float3(-.4,.8,-.4))));
   return fixed4(color.rgb*lerp(lighting,1,_Unlit),1);
 }
 ENDCG
 }
 }
}