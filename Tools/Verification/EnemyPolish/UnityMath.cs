// Headless numerical harness only. Mirrors the Unity Vector/Mathf operations used by the
// production field; it does not emulate Mesh, Physics, the GPU or networking.
using System;
namespace UnityEngine
{
    public struct Vector2 { public float x,y;public Vector2(float x,float y) {this.x=x;this.y=y;} }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) {this.x=x;this.y=y;this.z=z;}
        public static Vector3 zero => new Vector3();
        public static Vector3 up => new Vector3(0,1,0);
        public static Vector3 down => new Vector3(0,-1,0);
        public float sqrMagnitude => x*x+y*y+z*z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized { get {float length=magnitude;return length>1e-5f ? this/length : zero;} }
        public static Vector3 operator +(Vector3 a,Vector3 b) => new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x,-a.y,-a.z);
        public static Vector3 operator *(Vector3 a,float b) => new Vector3(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator /(Vector3 a,float b) => a*(1/b);
        public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 Cross(Vector3 a,Vector3 b) => new Vector3(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static Vector3 ClampMagnitude(Vector3 a,float b) => a.sqrMagnitude>b*b ? a.normalized*b : a;
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t) => LerpUnclamped(a,b,Mathf.Clamp01(t));
        public static Vector3 LerpUnclamped(Vector3 a,Vector3 b,float t) => a+(b-a)*t;
    }
    public static class Mathf
    {
        public const float PI=(float)Math.PI;
        public static float Sin(float v) => (float)Math.Sin(v);
        public static float Cos(float v) => (float)Math.Cos(v);
        public static float Exp(float v) => (float)Math.Exp(v);
        public static float Sqrt(float v) => (float)Math.Sqrt(v);
        public static float Clamp(float v,float a,float b) => v<a ? a : v>b ? b : v;
        public static float Clamp01(float v) => Clamp(v,0,1);
        public static int CeilToInt(float v) => (int)Math.Ceiling(v);
        public static float Max(float a,float b) => a>b ? a : b;
        public static int Max(int a,int b) => a>b ? a : b;
        public static float Min(float a,float b) => a<b ? a : b;
    }
}
