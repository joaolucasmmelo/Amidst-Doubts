# Contexto do Projeto

Documentos de design e status dos sistemas do Amidst Doubts: o que já foi feito, o que está em andamento e o que falta.

## Onde paramos

Cada documento tem uma seção **Status** com um bloco **Onde paramos** no topo, listando o que falta testar e o próximo passo. Hoje o trabalho ativo está no [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md) (fechamento de porta e Parte 4d em teste, depois Parte 5).

## Documentos

- [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md) — inimigos, zonas, salas e map bake.
- [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md) — arma em primeira pessoa, pipeline Blender → Unity, reload e animators.

## Convenções gerais

- Documentação e discussão em português; nomes no código, arquivos e mensagens de commit em inglês.
- Commits sem trailers de co-autoria automática.
- Implementação em partes pequenas, cada uma testada no `_Sandbox` antes da próxima.
- Fechar a Unity antes de dar pull (ela não recarrega sozinha).
- Ao terminar ou mudar o rumo de algum sistema, atualizar a seção **Status** do documento correspondente.
