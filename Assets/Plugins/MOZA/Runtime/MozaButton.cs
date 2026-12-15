namespace MOZA
{
    public enum MozaButton
    {
        None = 0,

        // Правый ромб.
        A = 1,
        B = 2,  // право
        X = 3,  // лево
        Y = 4,  // верх

        // Левая крестовина
        DpadUp = 5,
        DpadRight = 6,
        DpadDown = 7,
        DpadLeft = 8,

        // Правая крестовина
        RightDpadUp = 9,
        RightDpadRight = 10,
        RightDpadDown = 11,
        RightDpadLeft = 12,

        // Лепестки
        LeftPaddle = 13,
        RightPaddle = 14,

        // Левый верхний блок.
        N = 19,
        Wip = 20,
        FL = 21,

        // Левый нижний блок.
        Cam = 22,
        Radio = 23,
        S1 = 24,
        Home = 25,

        // Правый верхний блок.
        P = 32,
        Box = 33,
        PL = 34,

        // Правый нижний блок.
        R = 35,
        Start = 36,
        S2 = 37,
        Menu = 38,
    }

    public enum MozaDirection
    {
        None = 0,
        Up,
        UpRight,
        Right,
        DownRight,
        Down,
        DownLeft,
        Left,
        UpLeft,
    }
}
