# CrustacIA: identificação de crustáceos por imagem (C# / .NET 10)

Protótipo para o plano de trabalho "Inteligência artificial para identificação de crustáceos da Região Norte".

O **aplicativo Android é independente e funciona 100% offline**: você cadastra as espécies, fotografa os exemplares, **treina o modelo e identifica tudo no próprio celular**, sem computador, internet ou servidor. O computador continua sendo opcional, para quem quiser treinar com bancos de fotos maiores ou gerar relatórios para a dissertação.

```
CrustacIA/
├── .github/workflows/     Gera o APK automaticamente na nuvem do GitHub
├── modelo-base/           MobileNetV2 (ONNX, 8,8 MB): a CNN pré-treinada, igual em todos os projetos
├── src/CrustacIA.Core      Código comum: leitura da foto, CNN, classificador, métricas
├── src/CrustacIA.App       Aplicativo Android (.NET MAUI): banco de fotos + treino + identificação, offline
├── src/CrustacIA.Trainer   (opcional) Treina no computador com a pasta dados/
└── src/CrustacIA.Web       (opcional) Página web + API para usar no computador
```

## Como funciona

```
foto ──▶ MobileNetV2 (CNN pré-treinada) ──▶ 1280 características ──▶ camada final (suas espécies) ──▶ espécie + confiança
         modelo-base/*.onnx                                            modelo/classificador.json
```

1. **Transfer learning:** a MobileNetV2, já treinada com 1,2 milhão de imagens do ImageNet, transforma cada foto em 1280 números que descrevem formas, texturas e cores. Só a **camada final** é treinada com as suas espécies (regressão softmax com regularização L2, otimizador Adam e early stopping). Por isso bastam dezenas ou centenas de fotos por espécie.
2. **Mesmo código em todo lugar:** o app e o treinador do PC usam o **mesmo pipeline de treino** (`PipelineTreino`) e a mesma leitura da foto (rotação EXIF, recorte central, 224×224, normalização ImageNet). Treinar no celular ou no PC dá o mesmo tipo de modelo e as mesmas métricas.
3. **Divisão estratificada:** 70% treino, 15% validação e 15% teste, por espécie, com semente fixa.
4. **Data augmentation (só treino):** recorte, espelhamento, rotação ±15°, brilho e contraste. Também **equilibra as espécies** que têm menos fotos.
5. **Avaliação no teste:** acurácia, precisão, recall (= sensibilidade), F1 por espécie e médias macro, e matriz de confusão.

O modelo final da sua pesquisa são dois arquivos: `mobilenetv2-features.onnx` (fixo) e `classificador.json` (gerado pelo treino, com cerca de 25 KB por espécie).

## Requisitos

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (versão LTS, com suporte até novembro de 2028). Windows, Linux ou macOS (inclusive Mac com chip Apple).
- Para compilar o app no seu PC: **Visual Studio 2026** (ou 2022 atualizado) com a carga de trabalho **".NET Multi-platform App UI development"** (ou `dotnet workload install maui-android`) e um celular Android 7.0 ou mais novo.
- Não precisa de GPU. O treino roda em CPU em poucos minutos.

## Uso direto no celular (sem PC)

Depois de instalar o app (veja "Instalar no celular" abaixo), ele tem três abas:

**Banco de fotos**
- **+ Nova espécie**: digite o nome científico (ex.: *Ucides cordatus*).
- Toque na espécie e use **📷 Tirar fotos** (a câmera abre em sequência: tire, confirme, tire outra) ou **🖼️ Da galeria** (escolha várias de uma vez).
- Toque numa foto para excluí-la. No menu ⋮ da espécie dá para **renomear** ou **excluir**.
- Cada espécie precisa de **pelo menos 5 fotos** para entrar no treino; o app mostra quantas faltam.
- **Exportar .zip / Importar .zip**: backup do banco, transferência para outro celular, ou envio para o computador. O .zip tem o mesmo formato da pasta `dados/` do treinador do PC, nos dois sentidos.

**Treinar**
- Toque em **Treinar modelo**. O app mostra o progresso (analisando fotos → variações → treino → avaliação) e dá para cancelar.
- Ao terminar, aparecem a **acurácia, precisão, recall e F1**, uma tabela por espécie e a **matriz de confusão**. O novo modelo passa a ser usado na hora.
- Treinos seguintes são mais rápidos: o app guarda a análise de cada foto e só processa as novas.
- **Compartilhar modelo / relatório** envia o `classificador.json` e o `relatorio.txt` (por WhatsApp, e-mail, Drive…) para outro celular ou para a dissertação.

**Identificar**
- Tire a foto, toque em **Identificar espécie** e veja a espécie, a confiança e as 3 mais prováveis.
- **Salvar esta foto no banco de fotos**: depois de confirmar a espécie, guarde a foto. O próximo treino aprende com ela, e o modelo melhora com o uso em campo.

> Tempo de treino no celular: depende do aparelho e do número de fotos. Estimativa (não medida em aparelho real): algumas centenas de fotos devem levar de poucos minutos a uns 15 minutos num celular intermediário, e a primeira vez é a mais lenta. Desligar "Gerar variações" deixa bem mais rápido. A tela fica acesa durante o treino; deixe o app aberto.

## (Opcional) Treinar no computador

Útil para bancos grandes ou para rodar vários experimentos (sementes diferentes etc.). É o mesmo treino do app.

### 1. Organize as fotos

Crie a pasta `dados/` na raiz do projeto, com uma subpasta por espécie (ou descompacte ali um .zip exportado pelo app). O nome da pasta é o nome exibido (`_` vira espaço):

```
CrustacIA/dados/
├── Ucides_cordatus/            foto001.jpg, foto002.jpg, ...
├── Macrobrachium_amazonicum/   ...
└── Callinectes_bocourti/       ...
```

- Mínimo de **5 fotos por espécie**; para resultados confiáveis, procure ter **50 a 100 ou mais**.
- Aceita JPG, PNG, WebP, BMP e TIFF. Arquivos corrompidos são pulados com aviso.
- **Padronize a captura:** mesmo fundo, mesma vista (dorsal/ventral), escala e boa iluminação. Fotografe o animal **centralizado**, porque o modelo recorta o centro da imagem.

### 2. Treine o modelo

Na pasta `CrustacIA/`:

```bash
dotnet run --project src/CrustacIA.Trainer -c Release
```

No Visual Studio: defina `CrustacIA.Trainer` como projeto de inicialização e aperte F5. Ele encontra `dados/` sozinho.

| Opção | Padrão | Para quê |
|---|---|---|
| `--dados` | `dados/` | Pasta das fotos |
| `--saida` | `modelo/` | Onde salvar o modelo e os relatórios |
| `--aumento` | 3 | Variações por foto de treino (`0` desliga) |
| `--sem-balancear` | | Não equilibra espécies com poucas fotos |
| `--limiar` | 0.6 | Confiança abaixo da qual o app avisa para confirmar com especialista |
| `--semente` | 42 | Mude para repetir o experimento com outra divisão |
| `--l2`, `--epocas` | 0.001, 300 | Regularização e limite de épocas |

Arquivos gerados em `modelo/`:

| Arquivo | Conteúdo |
|---|---|
| `classificador.json` | **O modelo das suas espécies** (vai para o app) |
| `relatorio.txt` | Métricas por espécie + matriz de confusão (pronto para a dissertação) |
| `metricas.json` | As mesmas métricas em formato de dados |
| `erros_teste.csv` | Fotos de teste que o modelo errou, para revisão por especialista |
| `divisao.csv` | Em qual conjunto (treino/validação/teste) caiu cada foto |

## Aplicativo Android

### Instalar no celular

1. (Opcional) Se você treinou no PC, o `modelo/classificador.json` é **incluído automaticamente** no app ao compilar. Sem ele, o app abre sem modelo e você treina pelo próprio celular.
2. No celular, ative o **modo desenvolvedor** e a **depuração USB**, e conecte no computador.
3. No Visual Studio, abra `CrustacIA.sln`, escolha `CrustacIA.App` como projeto de inicialização, selecione o celular e aperte F5.

Ou pela linha de comando:
```bash
dotnet build src/CrustacIA.App -f net10.0-android -t:Run
```

### Gerar o APK para instalar em qualquer celular

```bash
dotnet publish src/CrustacIA.App -f net10.0-android -c Release
```

O `.apk` fica em `src/CrustacIA.App/bin/Release/net10.0-android/publish/` (o arquivo que termina em `-Signed.apk`). Envie por WhatsApp, Drive ou cabo e instale, permitindo "instalar apps desconhecidos". **Depois de instalado, não precisa de internet.**

### Modelo em uso

O app usa, nesta ordem: o modelo **treinado ou importado no celular**, ou o que **veio no app** (se foi compilado depois de um treino no PC). Na aba Treinar dá para importar um `classificador.json` ou apagar o modelo do celular.

## Distribuir o app para outras pessoas (qualquer lugar)

Como o app funciona **sem internet**, não precisa de servidor: basta a outra pessoa instalar o APK. Ela pode estar em outra cidade ou em outra rede.

### Opção A: APK gerado automaticamente pelo GitHub (recomendado)

O arquivo `.github/workflows/gerar-apk.yml` faz o GitHub compilar o APK na nuvem **a cada push** na branch `main`. Você não precisa de Visual Studio nem de Android SDK no PC.

1. Suba o projeto no GitHub (repositório **público**, para quem não tem acesso ao repositório conseguir baixar).
2. Abra a aba **Actions** do repositório e espere o "Gerar APK" ficar verde (uns 10 a 20 minutos na primeira vez).
3. Mande para quem você quiser este link, que sempre aponta para a versão mais nova:
   ```
   https://github.com/JoseVitor99/CrustacIA/releases/latest/download/CrustacIA.apk
   ```
4. A pessoa abre o link no celular Android, baixa, toca no arquivo e permite **"instalar apps desconhecidos"**.

Para gerar de novo sem mudar nada no código: aba **Actions → Gerar APK → Run workflow**.

### Opção B: gerar no seu PC e mandar o arquivo

```bash
dotnet publish src/CrustacIA.App -f net10.0-android -c Release
```

Envie o `*-Signed.apk` da pasta `src/CrustacIA.App/bin/Release/net10.0-android/publish/` por WhatsApp, Telegram ou Google Drive. Pelo WhatsApp, mande como **documento**.

### O modelo de espécies vai junto?

O APK leva a CNN base, mas o modelo **das suas espécies** só vai dentro dele se `modelo/classificador.json` estiver no projeto na hora de compilar. No GitHub, isso significa dar `git add modelo/classificador.json` e fazer push: o `.gitignore` já permite esse arquivo, mas não as fotos nem os relatórios. Sem ele, a pessoa pode:
- receber o modelo depois: na aba **Treinar**, toque em **Compartilhar modelo**; ela toca em **Importar modelo**;
- receber suas fotos: no **Banco de fotos**, toque em **Exportar .zip**; ela importa e treina no celular dela;
- ou montar o próprio banco de fotos e treinar.

### Atualizar sem perder os dados: chave de assinatura fixa

O Android só aceita instalar uma versão nova **por cima** da antiga (mantendo fotos e modelo) se as duas forem assinadas com a **mesma chave**. Sem configurar nada, cada APK do GitHub sai com uma chave temporária diferente, e aí é preciso desinstalar antes, o que apaga o banco de fotos. Faça isto uma vez:

1. Crie a chave no seu PC. O `keytool` vem com o Java, instalado junto com o Android no Visual Studio:
   ```bash
   keytool -genkeypair -v -keystore crustacia.keystore -alias crustacia -keyalg RSA -keysize 2048 -validity 10000
   ```
   Guarde o arquivo e a senha em lugar seguro, **fora do repositório**. Se perder, não dá mais para atualizar o app por cima.
2. Converta para texto. No PowerShell:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("crustacia.keystore")) | Set-Clipboard
   ```
   No Linux ou Mac: `base64 -w0 crustacia.keystore`.
3. No GitHub, vá em **Settings → Secrets and variables → Actions → New repository secret** e crie três segredos:
   - `ANDROID_KEYSTORE_BASE64`: o texto copiado no passo 2
   - `ANDROID_KEY_ALIAS`: `crustacia`
   - `ANDROID_KEY_PASSWORD`: a senha escolhida no passo 1

Daí em diante, todo APK gerado atualiza por cima do anterior. Por precaução, peça para a pessoa exportar o banco de fotos (.zip) antes de qualquer reinstalação.

### E se a pessoa tiver iPhone?

O app é só para Android. Publicar para iPhone exige um Mac e uma conta paga de desenvolvedor Apple. Para alguém com iPhone **ver** o projeto, use a página web: rode o `CrustacIA.Web` no seu PC e crie um link público temporário com o [Cloudflare Tunnel](https://developers.cloudflare.com/cloudflare-one/connections/connect-networks/do-more-with-tunnels/trycloudflare/):

```bash
dotnet run --project src/CrustacIA.Web -c Release --urls http://localhost:5000
cloudflared tunnel --url http://localhost:5000
```

O `cloudflared` mostra um endereço `https://….trycloudflare.com` que funciona de qualquer lugar **enquanto o seu PC estiver ligado** com os dois comandos rodando. Esse é o único caso em que o seu PC precisa ser servidor.

## (Opcional) Página web no computador

```bash
dotnet run --project src/CrustacIA.Web -c Release
```

Abra o endereço mostrado no terminal (ex.: `http://localhost:5000`). Ela usa os mesmos `modelo-base/` e `modelo/`.

API: `GET /api/status` e `POST /api/identificar` (multipart, campo `foto`):

```bash
curl -F "foto=@caranguejo.jpg" http://localhost:5000/api/identificar
```

## Para a metodologia da dissertação

- **Arquitetura:** MobileNetV2 pré-treinada no ImageNet (ONNX Model Zoo, `mobilenetv2-12`, camada de classificação removida) como extratora de características (1280 dimensões), seguida de um classificador softmax treinado com as espécies-alvo.
- **Pré-processamento:** correção de orientação EXIF, redimensionamento com recorte central para 224×224 px (interpolação bilinear) e normalização pela média e desvio do ImageNet.
- **Treino:** padronização z-score das características, Adam (taxa 0,001, lotes de 32), regularização L2 = 0,001, early stopping pela perda na validação (paciência de 25 épocas).
- **Treino e inferência embarcados:** extração de características (ONNX Runtime) e treino da camada final em C# executados no próprio dispositivo Android, sem conexão. O mesmo pipeline roda no computador para experimentos maiores.
- Para reprodutibilidade, registre a semente, o `divisao.csv` e o `relatorio.txt` de cada experimento.

## Limitações importantes

- O modelo **só conhece as espécies em que foi treinado**. Uma espécie nova recebe o nome da mais parecida, e é por isso que existe o aviso de baixa confiança.
- Métricas medidas com poucas fotos de teste variam muito. Informe o número de imagens por espécie ao relatar resultados.
- Fotos do mesmo indivíduo em treino e teste inflam a acurácia. A divisão é feita por foto, não por indivíduo: se tiver várias fotos de um mesmo espécime, prefira usar só uma ou duas por indivíduo.
- Só a camada final é treinada. Com muitas fotos (milhares), ajustar a rede inteira (*fine-tuning*) pode render mais acurácia. É um bom próximo passo.

## Créditos

MobileNetV2: Sandler et al., 2018, *MobileNetV2: Inverted Residuals and Linear Bottlenecks*. Pesos do [ONNX Model Zoo](https://github.com/onnx/models).
