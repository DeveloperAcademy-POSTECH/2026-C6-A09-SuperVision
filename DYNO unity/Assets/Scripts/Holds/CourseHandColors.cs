using UnityEngine;

namespace SuperVision.Climbing
{
    public static class CourseHandColors
    {
        static readonly Color Left = new Color(.10f, .65f, .85f);
        static readonly Color Right = new Color(1f, .52f, .16f);

        public static Color ForHand(int hand) => hand == 0 ? Left : Right;
    }
}
