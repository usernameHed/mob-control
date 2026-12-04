namespace MobControl.Crowd
{
    /// <summary>
    /// A gate as the simulation sees it: a line across part of the lane at height Z. A blue soldier crossing it from
    /// below, inside its span, is multiplied (Multiply copies in all) or joined by Add more, once per gate.
    /// X moves when the gate slides; the scene's Gate component writes it.
    /// </summary>
    public sealed class GateDef
    {
        public float X;
        public float Z;
        public float HalfWidth;
        public int Multiply = 2;
        public int Add;
        public int Bit;

        public GateDef(int index, float x, float z, float halfWidth, int multiply, int add)
        {
            Bit = 1 << index;
            X = x;
            Z = z;
            HalfWidth = halfWidth;
            Multiply = multiply;
            Add = add;
        }

        /// <summary>How many new soldiers one crossing makes.</summary>
        public int Clones
        {
            get { return ((Multiply > 1 ? Multiply - 1 : 0) + Add); }
        }
    }
}
