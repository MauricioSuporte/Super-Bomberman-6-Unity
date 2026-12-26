---
name: achievement-authoring
description: Adicione ou altere conquistas e desbloqueios do Super-Bomberman-6-Unity (personagem, modo, dificuldade ou fase liberada por um feito), com regra offline e online, ícone 32×32 no padrão, dica nos quatro idiomas, save antigo e testes. Use quando o usuário pedir para um personagem ou recurso ser liberado ao cumprir algo, criar uma conquista ou o ícone dela.
---

# Conquistas e desbloqueios

Uma conquista lê o perfil do jogador. A regra que muda o perfil fica em um só lugar, `PersonalAchievementEvent.ApplyTo`, e serve offline e online: o servidor escolhe quem participou e cada jogador aplica no próprio perfil. Exemplo completo mais recente: `GrampaBomber`, liberado ao vencer o Boss Rush no Fácil.

## 1. Regra

- `Assets/Scripts/Unlock/PersonalAchievementEvent.cs`: acrescente a recompensa na ação certa (`BattleMatchWin`, `CampaignStageClear`, `BossRushClear`, `KonamiCode`). `Add` evita repetição.
- Cada dificuldade é exata, salvo pedido contrário: vencer no Difícil não dá a recompensa do Fácil.
- Campanha também passa por `StageUnlockProgress`; atualize os dois caminhos.
- Uma ação nova no fim do enum muda o protocolo. Siga o contrato online.

## 2. Personagem como recompensa

- `UnlockProgress.IsStartingCharacter`: retire o personagem dali, se ele era inicial.
- `UnlockProgress.characterRewards`: acrescente **no fim**. A posição é o bit enviado à sala, então nunca reordene. A máscara é um `byte` e os oito bits estão ocupados: **a próxima recompensa exige ampliar o tipo**, em `CharacterUnlockMask`, `CanSelectWithMask`, `PersonalRosterChanged`, `OnlineVersionAuthenticator` e nas máscaras da sala, com aumento de `ProtocolVersion` e `supervisor.PROTOCOL`.
- `SkinUnlockHintCatalog.GetHint`: dica exibida no personagem bloqueado e na conquista. Procure antes em `UnlockText`: muitas dicas já existem. Uma nova precisa dos quatro idiomas em `GameTextDatabase.cs`.

## 3. Catálogo

`Assets/Scripts/Unlock/AchievementCatalog.cs`: `Character("<Pasta>")` depois dos outros personagens, ou uma entrada própria com `Id` permanente, textos, condição, ícone e aviso. O total da tela de conquistas e do encerramento vem dessa lista.

## 4. Quem já cumpriu

`SaveSystem.MigrateCharacterUnlocks` roda uma única vez por save. Recompensa nova que possa ser provada pelo save (tempos do Boss Rush, fases vencidas) entra logo depois dessa chamada, em `Normalize`, com verificação que possa repetir sem efeito.

## 5. Ícone

Personagem: moldura dourada com o quadro 2 da folha, parado de frente. Gere, não desenhe:

```powershell
python .codex/skills/achievement-authoring/scripts/make_icon.py check
python .codex/skills/achievement-authoring/scripts/make_icon.py make <Pasta> "<temporário>/preview.png"
```

`check` refaz os ícones publicados e deve dizer `same pixels` em todos. `make` grava o PNG de 32×32 e um `.meta` com GUID novo em `Resources/UI/Unlocks/Icons`. Acrescente a pasta em `PUBLISHED`. A moldura fica por cima do que passar da janela de 24×24. Abra a prévia e confira. Para modos e fases, use a mesma moldura com arte do próprio jogo dentro da janela.

## 6. Validar

- Teste a regra em `OnlineRoomSkinCatalogTests` (exemplo: `GrampaBomberIsTheRewardOfAnEasyBossRushOfflineAndOnline`): bloqueado em save novo e com as outras dificuldades, liberado com o feito, sem repetir, máscara online, dica e ícone.
- Rode os gates do [contrato offline/online](../../../Docs/multiplayer/contrato-validacao-offline-online.md).
- No jogo: conquista bloqueada e liberada na tela Conquistas, aviso de desbloqueio e seleção de personagem.
