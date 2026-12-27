using Godot;
using System;

namespace GuitarProGamer
{
    /// <summary>Shared guitar geometry. The nut is at x=0, with string six at y=0.6.</summary>
    internal sealed class InstrumentModel
    {
        public readonly Node3D Root = new();
        readonly ShaderMaterial[] strings = new ShaderMaterial[6], keys = new ShaderMaterial[6];
        readonly MeshInstance3D[] leads = new MeshInstance3D[6], coils = new MeshInstance3D[6];
        const float PostRadius = .102f;
        static float Gauge(int row) => .023f - .002f * row;
        readonly ShaderMaterial nickel = Finish(1), gold = Finish(2), dark = Finish(4);
        public static float PostX(int i) => -0.83f - 0.96f * Math.Min(i, 5-i);

        static ShaderMaterial Finish(int type)
        {
            var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/luthier.gdshader") };
            mat.SetShaderParameter("finish", type);
            return mat;
        }

        MeshInstance3D Part(Mesh mesh, Material material, Vector3 pos)
        {
            var m = new MeshInstance3D { Mesh = mesh, Position = pos, MaterialOverride = material };
            Root.AddChild(m);
            return m;
        }

        public static MeshInstance3D Board(float length, float pitch)
        {
            var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/fingerboard.gdshader"), RenderPriority = 2 };
            mat.SetShaderParameter("pitch", pitch);
            return new MeshInstance3D { Mesh = new BoxMesh { Size = new(length, 1.6f, .22f) },
                Position = new(length/2, 0, -.19f), MaterialOverride = mat };
        }

        public static CylinderMesh Wire(float radius, float length) => new()
        {
            TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 12, Rings = 0
        };

        // A single indexed tube per post, wound in opposite directions on the two banks.
        // Its first ring is tangent to the straight length of string leading to the nut.
        static ArrayMesh Winding(int row)
        {
            const int steps = 96, sides = 8;
            float radius = Gauge(row), direction = row < 3 ? -1 : 1;
            float turns = 2.4f + row * .2f;
            using var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            for (int k = 0; k <= steps; k++)
            {
                float t = (float)k / steps;
                float angle = direction * Mathf.Tau * turns * t;
                var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                var center = radial * (PostRadius + radius) + Vector3.Back * (.138f * t);
                for (int j = 0; j < sides; j++)
                {
                    float phi = direction * Mathf.Tau * j / sides;
                    var normal = radial * Mathf.Cos(phi) + Vector3.Back * Mathf.Sin(phi);
                    st.SetNormal(normal);
                    st.AddVertex(center + radius * normal);
                    if (k == 0) continue;
                    int a = (k-1)*sides + j, b = (k-1)*sides + (j+1)%sides;
                    st.AddIndex(a); st.AddIndex(b); st.AddIndex(a+sides);
                    st.AddIndex(b); st.AddIndex(b+sides); st.AddIndex(a+sides);
                }
            }
            return st.Commit();
        }

        // Extrude the outline with a sloping bevel around its face.
        static ArrayMesh Carve(Vector2[] outline, Vector2 center, float depth, float bevel)
        {
            using var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            Vector3 Face(Vector2 v) => new(v.X, v.Y, 0);
            Vector3 Edge(Vector2 v) => Face(v.Lerp(center, -bevel)) - Vector3.Back * bevel;
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                var n = (b-a).Cross(c-a).Normalized();
                st.SetNormal(n.Z < 0 ? -n : n);
                st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
            }
            var indices = Geometry2D.TriangulatePolygon(outline);
            for (int i=0; i<indices.Length; i+=3)
                Tri(Face(outline[indices[i]]), Face(outline[indices[i+1]]), Face(outline[indices[i+2]]));
            for (int i=0; i<outline.Length; i++)
            {
                var a = outline[i]; var b = outline[(i+1)%outline.Length];
                var u = Edge(a); var v = Edge(b);
                var down = Vector3.Forward * depth;
                Tri(Face(a), Face(b), u); Tri(u, Face(b), v);
                Tri(u, v, v+down); Tri(u, v+down, u+down);
            }
            return st.Commit();
        }

        public InstrumentModel(bool tuner)
        {
            Vector2[] outline = {
                new(-.07f,.74f), new(-.32f,.78f), new(-.5f,.91f), new(-.64f,.99f),
                new(-2.87f,1.05f), new(-3.13f,1.01f), new(-3.42f,.89f), new(-3.76f,.91f),
                new(-3.72f,.68f), new(-3.68f,.48f), new(-3.73f,.29f), new(-3.91f,0),
                new(-3.73f,-.29f), new(-3.68f,-.48f), new(-3.72f,-.68f), new(-3.76f,-.91f),
                new(-3.42f,-.89f), new(-3.13f,-1.01f), new(-2.87f,-1.05f), new(-.64f,-.99f),
                new(-.5f,-.91f), new(-.32f,-.78f), new(-.07f,-.74f)
            };
            var center = new Vector2(-2,0);
            Part(Carve(outline, center, .21f, .055f), gold, new(0,0,-.24f));
            Part(Carve(outline, center, .055f, .035f), Finish(0), new(0,0,-.18f));
            // Mother-of-pearl compass inlay on the crown.
            var star = new Vector2[8];
            for (int k=0;k<8;k++)
            {
                float a = Mathf.Pi*k/4;
                star[k] = new Vector2(.31f*Mathf.Cos(a), .47f*Mathf.Sin(a)) * (k%2==0 ? 1f : .31f);
            }
            Part(Carve(star, Vector2.Zero, .01f, .015f), gold, new(-3.34f,0,-.15f));
            Part(new BoxMesh { Size = new(.135f,1.59f,.27f) }, Finish(3), new(-.07f,0,-.125f));
            Vector2[] paddle = { new(-.19f,-.13f),new(.19f,-.13f),new(.25f,-.08f),new(.26f,.09f),
                new(.21f,.15f),new(.09f,.17f),new(-.09f,.17f),new(-.21f,.15f),new(-.26f,.09f),new(-.25f,-.08f) };
            var keyMesh = Carve(paddle, Vector2.Zero, .10f, .07f);
            var screw = Finish(6);
            for (int i=0;i<6;i++)
            {
                float x = PostX(i), side = i<3 ? 1 : -1;
                Part(Wire(.072f,.56f), nickel, new(x,side*1.14f,-.33f));
                Part(Wire(.113f,.1f), gold, new(x,side*1.14f,-.33f));
                keys[i] = Finish(1);
                var key = Part(keyMesh, keys[i], new(x,side*1.43f,-.21f));
                key.RotationDegrees = new Vector3(side*14, -12, side*3);
                void Disc(float radius, float z, Material mat, int segments=32)
                {
                    var mesh = Wire(radius,.06f); mesh.RadialSegments = segments;
                    mesh.TopRadius *= .87f;
                    Part(mesh,mat,new(x,side*.69f,z)).RotationDegrees = new(90,0,0);
                }
                Disc(.225f,-.15f,dark); Disc(.205f,-.115f,nickel);
                Disc(.166f,-.07f,gold,6); Disc(.124f,-.025f,dark);
                Part(Wire(PostRadius,.20f), nickel, new(x,side*.69f,.09f)).RotationDegrees = new(90,0,0);
                var cap = Wire(.119f,.055f);
                cap.RadialSegments = 48;
                cap.TopRadius = .105f;
                var head = Part(cap, screw, new(x,side*.69f,.211f));
                head.Basis = new Basis(Vector3.Back, Mathf.DegToRad(22+i*53))
                    * new Basis(Vector3.Right, Mathf.Pi/2);
                strings[i] = Finish(5);
                coils[i] = Part(Winding(i),strings[i],new(x,side*.69f,.025f));
                leads[i] = Part(Wire(1,1),strings[i],Vector3.Zero);
                if (tuner)
                {
                    float y = .6f - i*.24f;
                    var wire = Part(Wire(1,4.2f),strings[i],new(2.1f,y,.045f));
                    wire.RotationDegrees = new(0,0,90);
                    boardStrings[i] = wire;
                }
            }
            if (!tuner) return;
            Root.AddChild(Board(4.2f,1.2f));
            for (int i=1;i<=3;i++)
                Part(Wire(.038f,1.52f), nickel, new(i*1.2f,0,-.04f));
        }

        readonly MeshInstance3D[] boardStrings = new MeshInstance3D[6];

        public void SetString(int row, Color color, bool highlight = false, float? endY = null, bool visible = true)
        {
            float side = row<3 ? 1 : -1;
            var end = new Vector3(0,endY ?? (.6f-row*.24f),.045f);
            var coil = coils[row];
            coil.Visible = visible;
            var delta = new Vector2(end.X - coil.Position.X, end.Y - coil.Position.Y);
            float wrapRadius = PostRadius + Gauge(row);
            float angle = delta.Angle() - side * Mathf.Acos(wrapRadius / delta.Length());
            coil.Rotation = new(0,0,angle);
            var start = coil.Position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * wrapRadius;
            var d = end-start;
            float radius = highlight ? .042f : Gauge(row);
            var wire = leads[row];
            wire.Visible = visible;
            wire.Position = (start+end)/2;
            wire.Quaternion = new Quaternion(Vector3.Up,d.Normalized());
            wire.Scale = new(radius,d.Length(),radius);
            if (boardStrings[row] != null) boardStrings[row].Scale = new(radius,1,radius);
            strings[row].SetShaderParameter("tint",color);
            keys[row].SetShaderParameter("finish", highlight ? 5 : 1);
            keys[row].SetShaderParameter("tint",color);
        }
    }
}
