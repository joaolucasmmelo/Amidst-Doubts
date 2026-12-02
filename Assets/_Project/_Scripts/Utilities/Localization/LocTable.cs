// Every text the player sees, in English and Brazilian Portuguese. Loc finds a line by either column, so texts
// written in Portuguese in a scene (notes, doors) or in English in an asset (items) both work.
// {0}, {1}... are values filled in by the game (names, numbers). Line breaks and spacing don't need to match.
public static class LocTable
{
    public static readonly (string english, string portuguese)[] Entries =
    {
        // ---------- Control hints ----------
        ("Select", "Selecionar"),
        ("Confirm", "Confirmar"),
        ("Back", "Voltar"),
        ("Resume", "Retomar"),
        ("Move", "Mover"),
        ("Rotate", "Girar"),
        ("Place", "Posicionar"),
        ("Cancel", "Cancelar"),
        ("Navigate", "Navegar"),
        ("Combine with", "Combinar com"),
        ("Take", "Pegar"),
        ("Close", "Fechar"),
        ("Actions", "Ações"),
        ("Choose / Turn", "Escolher / Girar"),
        ("Try", "Tentar"),
        ("Mouse", "Mouse"),
        ("Read", "Ler"),

        // ---------- Main menu ----------
        ("New Game", "Novo Jogo"),
        ("Select Scene", "Selecionar Cena"),
        ("Options", "Opções"),
        ("Quit", "Sair"),
        ("prototype", "protótipo"),
        ("Begin a new game.", "Comece um novo jogo."),
        ("Choose any scene in the build (testing).", "Escolha qualquer cena do jogo (testes)."),
        ("Change the language of the game.", "Mude o idioma do jogo."),
        ("Close the game.", "Feche o jogo."),
        ("Load the scene \"{0}\".", "Carregar a cena \"{0}\"."),
        ("Return to the main menu.", "Volte ao menu principal."),
        ("Language: {0}", "Idioma: {0}"),
        ("Choose the language of menus, notes and messages.", "Escolha o idioma dos menus, notas e mensagens."),

        // ---------- Pause ----------
        ("Paused", "Pausado"),
        ("Continue", "Continuar"),
        ("Main Menu", "Menu Principal"),
        ("Quit Game", "Sair do Jogo"),
        ("Close this menu and return to the game.", "Feche este menu e volte ao jogo."),
        ("Leave the game and return to the main menu. Unsaved progress is lost.",
            "Saia da partida e volte ao menu principal. O progresso não salvo será perdido."),
        ("Close the game. Unsaved progress is lost.", "Feche o jogo. O progresso não salvo será perdido."),

        // ---------- Game over ----------
        ("You Died", "Você Morreu"),
        ("The doubts swallowed you whole.", "As dúvidas te engoliram por inteiro."),
        ("Try Again", "Tentar de Novo"),
        ("Restart this area from the beginning.", "Recomece esta área do início."),

        // ---------- Escape (end of the prototype) ----------
        ("You escaped.", "Você escapou."),
        ("Time  {0}", "Tempo  {0}"),
        ("{0}  Main menu", "{0}  Menu principal"),

        // ---------- Inventory ----------
        ("Condition", "Condição"),
        ("Fine", "Bem"),
        ("Caution", "Cuidado"),
        ("Danger", "Perigo"),
        ("Use", "Usar"),
        ("Equip", "Equipar"),
        ("Unequip", "Desequipar"),
        ("Inspect", "Examinar"),
        ("Combine", "Combinar"),
        ("Discard", "Descartar"),
        ("Store", "Guardar"),
        ("That doesn't work here.", "Isso não funciona aqui."),
        ("You can't use that now.", "Você não pode usar isso agora."),
        ("Discarded {0}.", "Você descartou: {0}."),
        ("Used {0}.", "Você usou: {0}."),
        ("Stored {0}.", "Guardado no baú: {0}."),
        ("Took {0}.", "Retirado do baú: {0}."),
        ("Select an item to combine with {0}.", "Escolha um item para combinar com {0}."),
        ("Select another item to combine with.", "Escolha outro item para combinar."),
        ("{0} and {1} can't be combined.", "{0} e {1} não podem ser combinados."),
        ("Not enough space for the combined item.", "Não há espaço para o item combinado."),
        ("Created {0}.", "Você criou: {0}."),
        ("ITEM BOX", "BAÚ"),
        ("Empty", "Vazio"),

        // ---------- Healing ----------
        ("All lives restored.", "Todas as vidas recuperadas."),
        ("Recovered 1 life.", "Você recuperou 1 vida."),
        ("Recovered 3 lives.", "Você recuperou 3 vidas."),
        ("Lives are already full.", "Suas vidas já estão cheias."),

        // ---------- Items ----------
        ("Pistol Ammo", "Munição de Pistola"),
        ("9mm rounds for the pistol.", "Balas 9mm para a pistola."),
        ("Ink", "Tinta"),
        ("A small pot of ink. Enough to write one entry in a diary and record your progress.",
            "Um pequeno pote de tinta. O suficiente para escrever um registro no diário e guardar o seu progresso."),
        ("Green Herb", "Erva Verde"),
        ("A medicinal herb. Restores 1 life.\nCombine green herbs to make a stronger mix.",
            "Uma erva medicinal. Recupera 1 vida.\nCombine ervas verdes para fazer uma mistura mais forte."),
        ("Mixed Herbs (G+G)", "Ervas Misturadas (V+V)"),
        ("Two green herbs ground together. Restores 3 lives.\nAdd one more green herb for a full recovery.",
            "Duas ervas verdes moídas juntas. Recupera 3 vidas.\nAdicione mais uma erva verde para uma recuperação completa."),
        ("Mixed Herbs (G+G+G)", "Ervas Misturadas (V+V+V)"),
        ("Three green herbs ground together. Restores all lives.", "Três ervas verdes moídas juntas. Recupera todas as vidas."),
        ("Serum", "Soro"),
        ("A bitter medicinal syrup in a small bottle. Drinking it restores all lives.",
            "Um xarope medicinal amargo num frasco pequeno. Bebê-lo recupera todas as vidas."),
        ("Brass Key", "Chave de Latão"),
        ("A small key with a brass emblem on its bow.", "Uma chave pequena com um emblema de latão na cabeça."),
        ("Iron Key", "Chave de Ferro"),
        ("A heavy, rusted iron key.", "Uma chave de ferro pesada e enferrujada."),
        ("Padlock Key", "Chave do Cadeado"),
        ("A short padlock key.", "Uma chave curta, de cadeado."),

        // ---------- Save (diary) ----------
        ("Save game", "Salvar jogo"),
        ("Load game", "Carregar jogo"),
        ("Delete save", "Apagar jogo salvo"),
        ("Leave", "Sair"),
        ("Yes", "Sim"),
        ("No", "Não"),
        ("{0}: {1}", "{0}: {1}"),
        ("Write on which page?", "Escrever em qual página?"),
        ("Read which page?", "Ler qual página?"),
        ("Tear out which page?", "Arrancar qual página?"),
        ("Write over page {0}?", "Escrever por cima da página {0}?"),
        ("Read page {0}?\n<size=70%>Anything since your last entry will be lost.</size>",
            "Ler a página {0}?\n<size=70%>Tudo o que aconteceu desde o seu último registro será perdido.</size>"),
        ("Tear out page {0}?\n<size=70%>It will be gone for good.</size>",
            "Arrancar a página {0}?\n<size=70%>Ela será perdida para sempre.</size>"),
        ("This page is blank.", "Esta página está em branco."),
        ("This page can't be read.", "Esta página não pode ser lida."),
        ("This page is already blank.", "Esta página já está em branco."),
        ("Page {0} torn out.", "Página {0} arrancada."),
        ("Written on page {0}.", "Escrito na página {0}."),
        ("You need {0} to write in the diary.", "Você precisa de {0} para escrever no diário."),
        ("Couldn't save: {0}", "Não foi possível salvar: {0}"),
        ("Couldn't load: {0}", "Não foi possível carregar: {0}"),
        ("Couldn't delete: {0}", "Não foi possível apagar: {0}"),
        ("- blank -", "- em branco -"),
        ("smudged, unreadable", "borrada, ilegível"),
        ("This slot is empty.", "Este espaço está vazio."),
        ("The save file is damaged.", "O arquivo de save está danificado."),
        ("This save was made by a newer version of the game.", "Este save foi feito numa versão mais nova do jogo."),
        ("Scene '{0}' is not in the build scene list.", "A cena '{0}' não está na lista de cenas do jogo."),

        // ---------- Doors ----------
        ("It's locked.", "Está trancada."),
        ("It's locked from the other side.", "Está trancada pelo outro lado."),
        ("You slid the bolt open.", "Você abriu o ferrolho."),
        ("The front door is jammed. It won't budge an inch.", "A porta da frente está emperrada. Não se mexe nem um centímetro."),

        // ---------- Intro (the detective's thoughts) ----------
        ("I knew from the start where this case would lead me...", "Eu sabia desde o início para onde esse caso ia me levar..."),
        ("But I had no idea of the calamity of this place.", "Mas não tinha ideia da calamidade deste lugar."),
        ("I NEED to find a way out of here if I want to find out who, or what, is creating these monsters...",
            "PRECISO dar um jeito de sair daqui se quiser descobrir quem, ou o quê, está criando esses monstros..."),

        // ---------- Notes and clues (House) ----------
        ("An oil landscape in a gilded frame. Someone scratched three numbers into the frame's brass plate: 3 1 7.",
            "Uma paisagem a óleo numa moldura dourada. Alguém riscou três números na placa de latão da moldura: 3 1 7."),
        ("A crayon drawing of a woman holding a cake. Underneath, in a child's handwriting: \"Mommy's birthday is in April. 04!\"",
            "Um desenho de giz de cera de uma mulher com um bolo. Embaixo, com letra de criança: \"O aniversário da mamãe é em abril. 04!\""),
        ("A photograph torn in half among the fabrics. On the back, in faded ink: \"...the 29th. Happy birthday, my love.\"",
            "Uma fotografia rasgada no meio dos tecidos. No verso, com tinta desbotada: \"...dia 29. Feliz aniversário, meu amor.\""),

        // ---------- Story letters (House) ----------
        // Mike's torn diary page (living room coffee table)
        ("Lately Daddy has been making strange noises at night... It's not the first time I've heard Mommy scream in the middle of the night.\n\nI hope Daddy is okay. I love Daddy.",
            "Ultimamente o papai tem feito uns barulhos estranhos durante a noite... Não é a primeira vez que escuto a mamãe gritar em plena madrugada.\n\nTomara que o papai esteja bem. Eu amo o papai."),
        // Johan's letter (pantry bookshelf, by the brass key)
        ("I haven't been feeling well since my last chemotherapy session with Dr. Sereika. He said there could be some side effects, but I don't know if the fevers I get at night and the migraines that come out of nowhere were expected...\n\nNot to mention the two times I passed out getting up to go to the bathroom and woke up to Maggie telling me I had been howling??? I didn't believe her. I thought she was joking.\n\nI hope the treatment works. I just want to stay alive, with Mike and Maggie.",
            "Não tenho me sentido bem desde a última quimioterapia com o doutor Sereika. Ele disse que poderia haver alguns efeitos colaterais, mas não sei se a febre que sinto durante a noite e as crises de enxaqueca que aparecem do nada estavam previstas...\n\nFora as duas vezes em que desmaiei ao levantar para ir ao banheiro e acordei com a Maggie me dizendo que eu estava urrando??? Não acreditei. Achei que ela estivesse brincando.\n\nEspero que o tratamento funcione. Eu só quero continuar vivo, junto do Mike e da Maggie."),
        // Maggie's letter (sewing table, beside the torn photo)
        ("I knew there was something wrong with that Dr. Sereika. From the first time I saw him, I knew that man was a maniac, by the way he treated my husband's cancer with humor and sadism.\n\nWe're doomed. Something is wrong with Johan. Last night, wounds opened up on his arm and his left eye turned purple. Even after all of this, he refuses to go to the hospital.",
            "Eu sabia que havia algo de errado com aquele doutor Sereika. Desde a primeira vez que o vi, eu soube que aquele homem era um maníaco, pelo jeito como tratou o câncer do meu marido com humor e sadismo.\n\nEstamos condenados. Tem algo de errado com o Johan. Ontem à noite, apareceram feridas no braço dele e o seu olho esquerdo ficou roxo. Mesmo depois de tudo isso, ele não quer ir ao hospital."),
    };
}
