// Screens made by code that take the input while shown (code screen, escape screen). The inventory,
// the interactor and the pause menu check this, like they check the save menu
public static class ModalScreens
{
    public static bool BlocksInput => CombinationLock.BlocksInput || EscapeScreen.IsShowing || IntroCutscene.IsPlaying;
}
