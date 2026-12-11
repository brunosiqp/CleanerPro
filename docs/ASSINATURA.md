# Assinatura digital do executável

Hoje o `CleanerPro.exe` e o instalador **não são assinados**, por isso o Windows SmartScreen avisa ao abrir. A release
publica o `SHA256SUMS.txt` para conferência. Assinar exige um certificado de verdade; um certificado autoassinado não resolve, porque
ninguém o reconhece como confiável.

## Caminhos possíveis

| Opção | Custo | Observação |
|---|---|---|
| [SignPath Foundation](https://signpath.org/) | gratuito para projetos de código aberto | Pede o pedido de aprovação do projeto; assina pelo GitHub Actions. |
| Azure Trusted Signing | pago, baixo | Exige verificação de identidade da conta Azure. |
| Certificado de assinatura de código (OV/EV) | pago | EV remove o aviso do SmartScreen mais rápido. |

## Como o workflow já está preparado

O `tools/installer/empacotar.ps1`, chamado pelo `ci.yml`, só assina se existirem dois segredos no repositório
(Settings → Secrets and variables → Actions), e só nas execuções de uma tag `v*`:

- `CODESIGN_PFX_BASE64`: o `.pfx` em Base64 (`[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))`);
- `CODESIGN_PFX_PASSWORD`: a senha do `.pfx`.

Sem os segredos, os arquivos saem como antes (sem assinatura, com o aviso nas notas). Com eles, o `.exe` e o
instalador são assinados com SHA-256 e carimbo de data/hora antes do cálculo dos hashes, e o aviso some das notas
(o `notas-da-release.ps1` confere a assinatura dos arquivos). Se escolher SignPath ou Azure Trusted Signing, esse
trecho do script troca pela ação do provedor.

## Atualização automática

Fica para depois da assinatura: um app que se baixa e se executa sozinho sem assinatura é justamente o que o
SmartScreen e os antivírus desconfiam. O plano é checar a última release do GitHub, mostrar o aviso na tela
"Sobre" e só então baixar, conferindo o SHA-256 e a assinatura.
