# Assinatura digital do executável

Hoje o `CleanerPro.exe` **não é assinado**, por isso o Windows SmartScreen avisa ao abrir. A release publica o
SHA-256 para conferência. Assinar exige um certificado de verdade; um certificado autoassinado não resolve, porque
ninguém o reconhece como confiável.

## Caminhos possíveis

| Opção | Custo | Observação |
|---|---|---|
| [SignPath Foundation](https://signpath.org/) | gratuito para projetos de código aberto | Pede o pedido de aprovação do projeto; assina pelo GitHub Actions. |
| Azure Trusted Signing | pago, baixo | Exige verificação de identidade da conta Azure. |
| Certificado de assinatura de código (OV/EV) | pago | EV remove o aviso do SmartScreen mais rápido. |

## Como o workflow já está preparado

O passo "Assinar o .exe" do `release.yml` só roda se existirem dois segredos no repositório
(Settings → Secrets and variables → Actions):

- `CODESIGN_PFX_BASE64`: o `.pfx` em Base64 (`[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))`);
- `CODESIGN_PFX_PASSWORD`: a senha do `.pfx`.

Sem os segredos, a release sai como antes (sem assinatura, com o aviso nas notas). Com eles, o `.exe` é assinado com
SHA-256 e carimbo de data/hora, e o aviso some das notas. Se escolher SignPath ou Azure Trusted Signing, esse passo
troca pela ação do provedor.

## Atualização automática

Fica para depois da assinatura: um app que se baixa e se executa sozinho sem assinatura é justamente o que o
SmartScreen e os antivírus desconfiam. O plano é checar a última release do GitHub, mostrar o aviso na tela
"Sobre" e só então baixar, conferindo o SHA-256 e a assinatura.
