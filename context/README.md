# Contexto do Projeto

Documentos de design e status dos sistemas do Amidst Doubts: o que já foi feito, o que está em andamento e o que falta.

## Onde paramos

Cada documento tem uma seção **Status** com um bloco **Onde paramos** no topo, listando o que falta testar e o próximo passo. Hoje o trabalho ativo é a **Parte 6 do [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md)**: Hollow mais esperto (Search ao perder o player) e com corpo lento de zumbi (`EnemyMotor`: giro lento com atraso, só anda para frente). Tudo feito e compilando, **nada testado na Unity ainda**; a lista de testes em ordem está no "Onde paramos" de lá. O [ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md) tem a Parte A testada, a Parte B (cabeça olhando o player) feita sem teste, e o trabalho ativo lá é o **andar procedural** (seção 8): P1 (pés no chão) e P2 (passos) testadas; P3 (bacia, coluna, braços, rolamento do pé) e P4 (`GaitProfile` com o jeito zumbi do Hollow) rodando (ajuste fino do `HollowGait`); P5 (cada Hollow diferente por seed) feita e compilando, falta testar. Próximo passo: testar a P5 e seguir ajustando o `HollowGait`. Novo trabalho ativo: **dano localizado** (Parte 7 do ENEMY_SYSTEM.md): 7a (hitboxes, multiplicador por parte) e 7b (braço inutilizado pende morto, ataque mais fraco) testadas; 7c (cai e rasteja, queda = `zombie walk`) falta confirmar o teste; 7d (reação ao tiro) testada. Agora: **Parte E** (ataque estilo RE2): E1 (preparação, investida com direção travada, acerto em cone, recuperação) testada; E2 (clip de ataque só da cintura para cima, pernas procedurais) testada; E3 (ritmo variado, rosnado opcional) testada; E4 (agarrada estilo RE2: investida que acerta agarra e morde; um aperto de E solta) feita, falta testar; detalhes na seção "Parte E" do ANIMATION_SYSTEM.md. O modelo do Hollow não está no repo: ver o "Onde paramos" do ANIMATION_SYSTEM.md para configurar numa máquina nova.

## Documentos

- [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md) — inimigos, zonas, salas e map bake.
- [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md) — arma em primeira pessoa, pipeline Blender → Unity, reload e animators.
- [ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md) — animação procedural dos inimigos: camadas, variação por seed, pipeline de modelo (em andamento).

## Convenções gerais

- Documentação e discussão em português; nomes no código, arquivos e mensagens de commit em inglês.
- Commits sem trailers de co-autoria automática.
- Implementação em partes pequenas, cada uma testada no `_Sandbox` antes da próxima.
- Fechar a Unity antes de dar pull (ela não recarrega sozinha).
- Ao terminar ou mudar o rumo de algum sistema, atualizar a seção **Status** do documento correspondente.
