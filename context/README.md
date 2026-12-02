# Contexto do Projeto

Documentos de design e status dos sistemas do Amidst Doubts: o que já foi feito, o que está em andamento e o que falta.

## Onde paramos

Cada documento tem uma seção **Status** com um bloco **Onde paramos** no topo, listando o que falta testar e o próximo passo.

**Última sessão (mapa: casa antiga):** ([MAP_DESIGN.md](MAP_DESIGN.md)) design da casa estilo RE2/RE3 (2 andares, ~30 min, fluxo de chaves e atalhos) e planta na grade de 2 m. **Tools > Amidst Doubts > Build House** gera a cena `House.unity` inteira em greybox ProBuilder (zonas, salas, portas, escadas, tetos) e roda o Bake Map: testado, sem erros. **Portas trancadas** na `Door` (chave do inventário usada sozinha, ferrolho de um lado) e `WorldMessage` (texto no rodapé): testado. Depois: gaveta e cofre com código (`CombinationLock`), pistas (`ExamineText`), saída com tela "Você escapou" (`EscapeScreen`), gatilho do Ato 4 (`ItemTrigger`), inimigos e itens por tabela e arrastáveis na cena, brilho nos itens (`ItemGlint`), ferrolhos salvos, textos do jogador em português. **Vida baixa** no `DamageFlash` (UI/GameOver): com 3 vidas ou menos a borda vermelha fica constante e pulsa como batimento, mais forte e rápida em 2 e 1 (não testado; menu do componente tem "Debug: Lose a life").

**Sessão anterior (Hollow novo e combate):**
- **Hollow novo, desmembrável** ([ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md), "Onde paramos"): modelo low-poly limpo e cortado em 6 peças por script (`SourceArt/Hollow/build_hollow.py`), Humanoid por **Setup Hollow Model** (que roda os outros setups). Testado: andar, olhar (eixo da mira corrigido), ajuste ao vivo (`Live Tuning`, esteira `EnemyTreadmill`), limites da perna, Body Rock, investida mais longa, reação por parte (slow, empurrão e coluna para trás na cabeça/perna). Feito e em teste: braços e pernas saindo direto (vida por parte: cabeça, tronco, braços, pernas), sangue no tiro, cabeça explodindo, morte em **ragdoll**, queda nova (camada Stand com gravidade), rastejar mais lento por membro perdido, **ataque rastejando** (clip feito no Blender, `build_crawl_attack.py`) que agarra e faz o player olhar para baixo, player travado durante agarrão (sem reload, sem inventário).
- **IA** ([ENEMY_SYSTEM.md](ENEMY_SYSTEM.md)): portas sem bugs com o Hollow (porta não inverte, travessia confere a porta, porta fechada na cara = ele bate até arrombar, folha recortada do NavMesh, motor desliza na folha); **audição e memória** (passos e tiro só no mesmo cômodo, memória de 1.5 s, reação a tiro); **andar estilo RE2** (anda reto enquanto vira, `turnSlowdown`).
- **Arma** ([WEAPON_SYSTEM.md](WEAPON_SYSTEM.md)): **mira com zoom** (botão direito) e **espalhamento** dos tiros com **crosshair** que abre e fecha; tiro instantâneo (clip começa no pico do coice); **weapon sway** e inércia do movimento no `SK_FP_Arms_Pistol`.
- **Áudio** (seção abaixo): só ambiência (drone + stinger "visto"); efeitos descartados, banco de sons pronto e mudo.

**Para testar na próxima vez** (rodar os menus se ainda não rodou: Setup Hollow Animator, Setup Hollow Dismember, Setup Viewmodel Animators, Setup Weapon Sway, Setup Ambience, Setup Sound Bank): queda e rastejar com ataque e agarrão no chão; ragdoll e cabeça explodindo; mira e crosshair; audição; porta fechada na cara.

**Ainda pendente**: 4d e Search sem teste completo (ENEMY_SYSTEM); E4 (agarrada em pé) confirmar; P5 (variação por seed). O modelo antigo do Mixamo virou `Hollow Model Old.fbx` (LFS) e ainda é o Avatar de origem dos clips do Mixamo: não apagar.

**Próximos:** sons bons (baixar à mão: voz do Hollow, tiro, reload, gore, portas); coice e balanço procedurais da câmera; kit modular do mapa ([MAP_ASSETS.md](MAP_ASSETS.md)).

## Documentos

- [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md) — inimigos, zonas, salas e map bake.
- [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md) — arma em primeira pessoa, pipeline Blender → Unity, reload e animators.
- [ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md) — animação procedural dos inimigos: camadas, variação por seed, pipeline de modelo (em andamento).
- [MAP_DESIGN.md](MAP_DESIGN.md) — design do mapa da casa: fluxo, planta, zonas, gerador Build House e trancas.
- [MAP_ASSETS.md](MAP_ASSETS.md) — kit modular do mapa gerado por script no Blender: regras da grade, texturas e processo (não começado).

## Áudio

- Por enquanto só ambiência, em `Assets/_Project/Audio/Music/` (sintetizada, `SourceArt/Audio/generate_sfx.py`; créditos em `Audio/CREDITS.md`). Os efeitos sintetizados e os do Kenney foram descartados (ruins). Faltam efeitos bons: voz do Hollow, tiro, reload, gore, portas, passos (OpenGameArt CC0 ou Sonniss, baixados à mão).
- **Ambiência** (`Audio/AmbiencePlayer.cs`, no Player por **Tools > Amidst Doubts > Setup Ambience**): `AMB_Drone` em loop constante, plano, volume `droneVolume` 0.3 subindo e descendo devagar (Perlin, `droneSwell` 0.4, ~`droneSwellPeriod` 25 s); `STG_Spotted` (sorteado) quando algum inimigo passa a ver o player depois de `calmTime` 15 s sem ninguém vendo, no máximo um a cada `stingerCooldown` 30 s. `Audio/AmbientHum.cs`: loop 3D num ponto do mapa (`AMB_Hum` numa lâmpada ou caixa de luz; perto 1 m, some em 8 m).
- **Banco de efeitos** pronto para quando houver sons: `Audio/SoundBank.cs` (asset em `Resources/SoundBank`), **Tools > Amidst Doubts > Setup Sound Bank** junta `Audio/SFX` por nome sem o número (`SFX_Door_Bash_01..` → `SFX_Door_Bash`). Eventos já ligados, mudos sem arquivo (nomes em `Sounds`): passos do player (`SFX_Player_Step_Wood`), cápsula (`SFX_Pistol_Casing`), passos do Hollow (`SFX_Hollow_Step`), pancada e batida de porta (`SFX_Door_Bash`, `SFX_Door_Slam`), corpo caindo (`SFX_Hollow_BodyFall`, queda e ragdoll via `ImpactSound`), tiro na carne (`SFX_Gore_FleshHit`) e pedaços caindo (`SFX_Gore_Splat`). Para ligar um som: arquivo `SFX_<nome>_NN` em `Audio/SFX/<categoria>/` e rodar o Setup Sound Bank.

## Convenções gerais

- Documentação e discussão em português; nomes no código, arquivos e mensagens de commit em inglês.
- Commits sem trailers de co-autoria automática.
- Implementação em partes pequenas, cada uma testada no `_Sandbox` antes da próxima.
- Fechar a Unity antes de dar pull (ela não recarrega sozinha).
- Ao terminar ou mudar o rumo de algum sistema, atualizar a seção **Status** do documento correspondente.
