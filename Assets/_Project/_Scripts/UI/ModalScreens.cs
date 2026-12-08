// Screens made by code that take the input while shown (code screen, escape screen, a note being read). The inventory,
// the interactor and the pause menu check this, like they check the save menu
public static class ModalScreens
{
    public static bool BlocksInput => CombinationLock.BlocksInput || NoteReader.BlocksInput || PickupNotice.BlocksInput || ControlsGuide.BlocksInput || EscapeScreen.IsShowing || IntroCutscene.IsPlaying;
}
