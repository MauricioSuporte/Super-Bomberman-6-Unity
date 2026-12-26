---
name: playable-character-authoring
description: Adicione um personagem jogável (Bomber) ao Super-Bomberman-6-Unity a partir de uma folha de sprites, com paletas, retratos, animações próprias, desbloqueio e testes. Use quando o usuário enviar a folha de um novo Bomber ou pedir para trocar a folha, as animações ou a disponibilidade de um personagem existente. Não se aplica a inimigos, chefes ou a uma paleta isolada.
---

# Personagens jogáveis

O elenco é descoberto por pasta. Uma pasta em `Assets/Resources/Sprites/Bombers/<Nome>` com folha e paleta já vira personagem: não edite `BomberCharacter`, cenas ou listas serializadas. O ID salvo vem do nome da pasta, então **nunca renomeie uma pasta publicada**.

Leia o `AGENTS.md` e [o mapa de personagens](../super-bomberman-6-unity/references/characters-and-skins.md). Exemplo completo mais recente: `GrampaBomber`.

## 1. Conferir a folha

```powershell
python .codex/skills/playable-character-authoring/scripts/import_character.py inspect "<folha.png>" --preview "<temporário>/preview.png"
```

Abra a prévia, que mostra o índice de cada quadro. A folha tem 1536×512, células de 64×64 e o modelo do Bomberman:

| Índices | Uso |
| --- | --- |
| 0–22, 23–45, 46–68, 70–92 | Baixo, direita, esquerda e cima: andar, luva, montado, mola, queda, corda e soco |
| 94–98 | Tempo esgotado |
| 99–102 | Atordoado |
| 103–107 | Encurralado |
| 108–110 | Início da vitória |
| 112–127 | Morte |
| 128 em diante | Quadros próprios, em ordem de leitura: inatividade e resto da vitória |
| Quatro últimos | Cabeças: baixo, esquerda, direita, cima |

69, 93, 111 e a célula da linha 5, coluna 23, contêm pedaços dos retratos. Não os use em animações. Compare com o Bomberman célula por célula: `LadyBomber` e `BigBomber`, por exemplo, deslocam índices e exigem tabelas próprias também para morte ou cabeças.

Atenção ao aviso de quadros vazios. O script pula essas células, e uma sequência que cite um índice ausente é descartada em silêncio: o personagem fica com a animação anterior.

## 2. Importar

```powershell
python .codex/skills/playable-character-authoring/scripts/import_character.py import "<folha.png>" <Nome>
```

- `<Nome>` é PascalCase só com letras. Dígito no fim é lido como folha de paleta gerada.
- Sem `--palette`, usa a paleta padrão do Bomberman (coluna 0 é a referência, 25 variantes). As cores da folha que não estão na coluna 0 ficam iguais em todas as variantes; confira se é o desejado para pele, barba e acessórios.
- Para paleta própria, passe um PNG que já esteja em `Assets` com `.meta`. Ela pode exigir ajustes no cursor (`BomberPortraitSelectionCursor`) e no gerador de seleção, que hoje tratam Kamikaze, Bookworm e Cossack por nome.
- Só importe a versão final da folha. Os geradores pulam folhas de paleta que já existem; para trocar a arte depois, remova as folhas geradas daquele personagem, com seus `.meta`, e gere de novo.

## 3. Animações

Em `Assets/Scripts/Skin/PlayerBomberSkinController.cs`, declare as tabelas do personagem e ligue-as pelo nome da pasta:

- `GetAfkFrames` e `GetAfkSpeedMultiplier`
- `GetEndStageFrames`: usada também na seleção e no resultado da batalha. Toca uma vez e segura o último quadro, salvo `ShouldLoopEndStage`
- `GetTimeOverFrames` e `ShouldPingPongTimeOver`: desligue o vaivém quando algo sai voando, como lágrimas
- `GetDeathFrames`, `GetCorneredFrames`, `stunFrames` e `headFrames`: só se a folha fugir do modelo

Decida olhando os quadros, não só a contagem.

## 4. Disponibilidade

Sem esta etapa o personagem aparece bloqueado para sempre. Se o usuário não disser, deixe-o inicial e avise.

- **Inicial:** acrescente a pasta em `UnlockProgress.IsStartingCharacter`. Vale offline e online.
- **Recompensa:** acrescente ao fim de `UnlockProgress.characterRewards`, sem reordenar, e atualize `PersonalAchievementEvent`, `StageUnlockProgress`, `SaveSystem.MigrateCharacterUnlocks`, `AchievementCatalog`, `SkinUnlockHintCatalog`, textos nos quatro idiomas e o ícone 32×32 em `Resources/UI/Unlocks/Icons`. A máscara online é um `byte` com sete bits usados: cabe só mais uma recompensa. Depois disso, ampliar o tipo muda o protocolo e exige o bump descrito no contrato online.

## 5. Retratos e geração

- **HUD:** saem da coluna de seis molduras vermelhas de 32×32 da folha, na ordem padrão, morto, tempo esgotado, encurralado, inatividade e vitória.
- **Seleção:** arte própria de 32×64 (neutro em cima, focado embaixo) em `Assets/Sprites/CharacterSelect/<Nome>.png`, com as cores da coluna 0 de `SelectionPalette.png`. Sem ela, a seleção usa o retrato do HUD. Não invente essa arte; avise o usuário.

Feche o Editor conforme o `AGENTS.md` e gere tudo em lote com `Tools/Ci/release.py:unity`, usando `-quit -executeMethod BomberSkinSheetGenerator.GenerateMissingBombermanSheets`. No Editor aberto, a recompilação já dispara a geração. Confira:

- uma folha por variante em `Generated/<Nome>`, com a `1` fatiada e as demais como sprite único
- seis retratos por variante em `Sprites/Portraits/<Nome>`
- `character:<Nome>` e as linhas `frames:` em `BomberSkinCatalog.txt`
- nenhum arquivo de outro personagem alterado no `git status`

## 6. Validar

- Em `OnlineRoomSkinCatalogTests`, acrescente o ID impresso pelo script a `SkinCatalogKeepsExistingCustomCharacterIds`. `EveryCharacterAnimationFrameExistsInItsSheet` já cobre o novo personagem. Cubra a disponibilidade escolhida.
- Rode os gates do [contrato offline/online](../../../Docs/multiplayer/contrato-validacao-offline-online.md): EditMode completo e as duas suítes Python.
- A suíte EditMode regrava `Resources/CoopScenes`, `OnlineBattleAudio.asset` e uma fonte. Cada build regenera os catálogos, inclusive com os sprites do novo personagem. Se esses arquivos estavam limpos antes do teste, restaure-os para não misturar mudanças de outras tarefas.
- Confira no jogo, offline e com servidor dedicado e dois clientes: seleção, andar, inatividade, soco, luva, montaria, morte, tempo esgotado, vitória e HUD. Clientes de versões anteriores não têm as folhas novas, então publique cliente e servidor juntos.
- Informe o que não foi conferido visualmente. Teste automatizado não aprova a aparência.
