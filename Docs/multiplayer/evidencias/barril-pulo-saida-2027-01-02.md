# Inimigos sob o barril, Pulo L e saída no teleporte (02/01/2027)

Protocolo 104. Development build Windows, servidor dedicado e dois clientes na mesma máquina, sem perda de pacote. Arquivos brutos ficaram fora do repositório.

| Cenário | Comando | Resultado |
| --- | --- | --- |
| Cada tipo de inimigo do criador recebe o esmagamento | `-r06-offline-stage Stage_1-1 -campaign-probe foes` | 132 de 136 achatam e param. Ficam de fora três chefes gigantes e o SeaBalloon submerso |
| Barril real sobre inimigos | o mesmo; `smoke_full_clients.py --scene Stage_1-1 --coop-world --rendered --extra-args="-campaign-probe foes"` | Os que estavam no caminho achataram; os dois clientes mostraram os mesmos achatados do servidor |
| Pulo L pedido em todo quadro por 8 s | o mesmo | 10 pulos, sempre com 0,50 s ou mais no chão |
| Saída entre dois teleportes | o mesmo | O jogador passou por cima e a fase seguiu; a pé, a saída funcionou (offline) |
| Porta do Roguelike sob quem está sem colisor | `Tools/Roguelike/smoke_online.py` | Nenhuma porta escolhida até o colisor voltar |

O quarto inimigo da prova do barril escapou em algumas execuções. O BaboSB3 anda mesmo com `speed` zero e às vezes sai do caminho antes da queda.

O colisor do jogador já ficava desligado no teleporte das fases de aventura. O Roguelike escolhia portas e prêmios só pela posição, e por isso é a causa provável do relato; o defeito original não foi reproduzido antes da correção.

`smoke_online.py` acusava a sala 5 sem desenhos: a amostra saía 0,5 s depois da escolha da maldição, e as portas abrem de propósito aos 0,55 s. A amostra agora espera a abertura.

## Limites

- Sem três ou quatro clientes, WAN, perda de pacote, Android, PortMaster, Linux, macOS ou PS5.
- O fogo sobre quem acabou de pular não foi medido; foi medido o tempo no chão com o colisor ligado.
- Chefes bomber sob o barril do criador não foram executados.
