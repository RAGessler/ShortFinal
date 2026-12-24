using UnityEngine;
using UnityEngine.UI;

namespace ShortFinal
{
    // The approach from the side: the ground and buildings under it and the glide path over them.
    // The runway is on the right, so you fly in from the left. Distances in metres before the touchdown point,
    // heights in metres above it.
    internal sealed class SideView : MaskableGraphic
    {
        internal readonly float[] Heights = new float[161]; // highest thing under the approach, every Step
        internal int Known;       // how many of them have been looked up
        internal float Step = 100f, Range = 10000f, Top = 600f, Bottom, Tick = 1000f;
        internal float Glide, Level, Turn, Strip; // degrees, height before the glide path, end of the turn onto final or 0, runway length
        internal Color Line = Color.green, Alert = Color.red;

        private const float Beyond = 0.07f; // of the width, for the runway itself
        private Rect box;

        private float X(float along) { return box.xMax - box.width * (along / Range * (1f - Beyond) + Beyond); }
        private float Y(float height) { return Mathf.Clamp(box.yMin + box.height * (height - Bottom) / Mathf.Max(1f, Top - Bottom), box.yMin, box.yMax); }

        private float Path(float along) { return Guidance.ApproachHeight(along, Glide, Level); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            box = rectTransform.rect;
            if (box.width < 10f || Range <= 0f) return;
            Quad(mesh, new Vector2(box.xMin, box.yMin), new Vector2(box.xMin, box.yMax), new Vector2(box.xMax, box.yMax), new Vector2(box.xMax, box.yMin), new Color(0f, 0f, 0f, 0.45f));

            Color faint = Line, ground = new Color(Line.r * 0.35f, Line.g * 0.45f, Line.b * 0.35f, 0.75f);
            faint.a = 0.18f;
            if (Tick > 0f) for (float a = Tick; a < Range; a += Tick) Stroke(mesh, new Vector2(X(a), box.yMin), new Vector2(X(a), box.yMax), 1f, faint);

            Color edge = Line;
            edge.a = 0.7f;
            for (int i = 0; i + 1 < Known && i * Step < Range; i++)
            {
                float near = i * Step, far = Mathf.Min(Range, near + Step);
                Vector2 a = new Vector2(X(near), Y(Heights[i])), b = new Vector2(X(far), Y(Heights[i + 1]));
                // What the glide path has to be this steep for, or does not clear.
                bool tight = Holds(i) || Holds(i + 1);
                bool wet = Heights[i] <= Sea + 1f && Heights[i + 1] <= Sea + 1f;
                Color fill = wet ? new Color(0.1f, 0.35f, 0.6f, 0.75f) : tight ? new Color(Alert.r, Alert.g, Alert.b, 0.55f) : ground;
                Quad(mesh, new Vector2(b.x, box.yMin), b, a, new Vector2(a.x, box.yMin), fill);
                Stroke(mesh, b, a, 1.5f, wet ? new Color(0.35f, 0.65f, 0.95f, 0.8f) : tight ? Alert : edge);
            }

            // Level, then down the glide path.
            float down = Glide > 0f ? Mathf.Min(Range, Level / Mathf.Tan(Glide * Mathf.Deg2Rad)) : 0f;
            if (Glide > 0f)
            {
                Stroke(mesh, new Vector2(X(down), Y(Path(down))), new Vector2(X(0f), Y(0f)), 2f, Line);
                if (down < Range) Stroke(mesh, new Vector2(X(Range), Y(Level)), new Vector2(X(down), Y(Level)), 2f, Line);
                if (Turn > 0f && Turn < Range) // where the turn onto final ends
                    Stroke(mesh, new Vector2(X(Turn), Y(Path(Turn)) - 6f), new Vector2(X(Turn), Y(Path(Turn)) + 6f), 2f, Line);
            }
            Stroke(mesh, new Vector2(X(0f), Y(0f)), new Vector2(Mathf.Min(box.xMax, X(-Strip)), Y(0f)), 4f, Color.white);

            Stroke(mesh, new Vector2(box.xMin, box.yMin), new Vector2(box.xMin, box.yMax), 1f, edge);
            Stroke(mesh, new Vector2(box.xMax, box.yMin), new Vector2(box.xMax, box.yMax), 1f, edge);
            Stroke(mesh, new Vector2(box.xMin, box.yMin), new Vector2(box.xMax, box.yMin), 1f, edge);
            Stroke(mesh, new Vector2(box.xMin, box.yMax), new Vector2(box.xMax, box.yMax), 1f, edge);
        }

        internal float Sea = float.MinValue; // its height, seen from the touchdown point
        internal float Normal; // degrees, with nothing in the way

        private bool Holds(int i)
        {
            float need = Slopes.Over(Heights[i]), path = Path(i * Step);
            if (need <= 0f || i == 0) return false;
            return need > path + 5f || (Glide > Normal + 0.15f && need > Guidance.PathHeight(i * Step, Glide) * 0.97f);
        }

        private static void Vertex(VertexHelper mesh, Vector2 at, Color c)
        {
            mesh.AddVert(at, c, Vector2.zero);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color colour)
        {
            int n = mesh.currentVertCount;
            Vertex(mesh, a, colour);
            Vertex(mesh, b, colour);
            Vertex(mesh, c, colour);
            Vertex(mesh, d, colour);
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }

        private static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color colour)
        {
            Vector2 way = (b - a).normalized, out_ = new Vector2(-way.y, way.x) * (width * 0.5f);
            Quad(mesh, a - out_, a + out_, b + out_, b - out_, colour);
        }
    }
}
