# XamlCheck

Valida, contra os assemblies reais do WPF, todo atributo do XAML que é convertido a partir de texto
(enums, `FontWeight`, `Cursor`, `Key`...). Esse tipo de erro **não** é pego pelo compilador e só
aparece quando a janela abre — foi assim que o `FontWeight="SemiLight"` derrubou a v5.0.2.

```bash
dotnet run --project tools/XamlCheck -c Release -- <pasta ref do WPF> src/CleanerPro
```

A pasta ref do WPF fica no cache do NuGet depois do primeiro build, por exemplo:
`~/.nuget/packages/microsoft.windowsdesktop.app.ref/8.0.x/ref/net8.0`
(no Windows: `%USERPROFILE%\.nuget\packages\microsoft.windowsdesktop.app.ref\8.0.x\ref\net8.0`).

**Falsos positivos conhecidos** (podem ser ignorados):
- `Source="..."` em `ResourceDictionary`/`Image` (nome coincide com `PathAnimationSource`).
- `Modifiers="Ctrl"` (o conversor aceita `Ctrl` como apelido de `Control`).
