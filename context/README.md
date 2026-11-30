# Contexto do Projeto

Documentos de design e status dos sistemas do Amidst Doubts: o que já foi feito, o que está em andamento e o que falta.

## Onde paramos

Cada documento tem uma seção **Status** com um bloco **Onde paramos** no topo, listando o que falta testar e o próximo passo.

**Últimas sessões (testado):**
- [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md): viewmodel novo (braços com luva + pistola, animados no Blender) no Player, com Idle, Walk, Run, Stop, Alert, Fire aditivo e Reload; corrida (Shift) e alerta depois do tiro. Os fontes do Blender estão em `SourceArt/Player/` (Git LFS).
- [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md): revisão das portas com os Hollows (empurrões, folha recortada do NavMesh, Hollow forçando a porta, investida que para na folha) e o player empurrando inimigos.

**Ainda pendente** (detalhes no "Onde paramos" de cada documento): Parte 6 do ENEMY_SYSTEM (Search, motor de zumbi) e a 4d sem teste completo; 7c (cair e rastejar) falta confirmar; Parte E4 (agarrada com mordida) feita, falta testar ([ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md)); P5 do andar procedural (variação por seed) falta testar. O modelo do Hollow não está no repo: ver o "Onde paramos" do ANIMATION_SYSTEM.md para configurar numa máquina nova.

**Próximos:** coice e balanço procedurais da câmera (WEAPON_SYSTEM); kit modular do mapa ([MAP_ASSETS.md](MAP_ASSETS.md), não começado); Build Test House.

## Documentos

- [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md) — inimigos, zonas, salas e map bake.
- [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md) — arma em primeira pessoa, pipeline Blender → Unity, reload e animators.
- [ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md) — animação procedural dos inimigos: camadas, variação por seed, pipeline de modelo (em andamento).
- [MAP_ASSETS.md](MAP_ASSETS.md) — kit modular do mapa gerado por script no Blender: regras da grade, texturas e processo (não começado).

## Convenções gerais

- Documentação e discussão em português; nomes no código, arquivos e mensagens de commit em inglês.
- Commits sem trailers de co-autoria automática.
- Implementação em partes pequenas, cada uma testada no `_Sandbox` antes da próxima.
- Fechar a Unity antes de dar pull (ela não recarrega sozinha).
- Ao terminar ou mudar o rumo de algum sistema, atualizar a seção **Status** do documento correspondente.
