public static class TitleScreenSkip
{
    public static bool SkipNextIntro;
    static bool introShown;

    // The intro belongs to the start of the game. Coming back from any other scene goes straight to the menu.
    public static bool ConsumeIntro()
    {
        bool play = !introShown && !SkipNextIntro;
        introShown = true;
        SkipNextIntro = false;
        return play;
    }

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => introShown = SkipNextIntro = false;

    public static bool OpenStageCreator; // The cursor waits where the player left the title screen.
}