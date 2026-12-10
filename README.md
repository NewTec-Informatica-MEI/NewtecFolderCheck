# Newtec Folder Check

Programa para Windows que compara pastas, encontra vídeos, fotos e músicas duplicados e lista os arquivos que existem numa pasta e faltam em outra, usando inteligência artificial.

**Newtec Folder Check é uma versão modificada do [Video Duplicate Finder](https://github.com/0x90d/videoduplicatefinder), de 0x90d**, e é distribuído sob a **GNU Affero General Public License v3 (AGPL-3.0)**. Veja `LICENSE`, `MODIFICACOES.md` e `AVISOS-TERCEIROS.txt`.

- Código-fonte: https://github.com/NewTec-Informatica-MEI/NewtecFolderCheck
- Desenvolvedor: Uilio Duarte — newtec.informatica.mei@gmail.com
- Contrato de uso: pasta `Contrato` (inglês, português e espanhol)
- Política de privacidade: `Contrato/PRIVACY-pt.md` (e `-en`, `-es`)

## Como compilar
Requer o SDK do .NET (versão usada no projeto) e, para montar o pacote completo, o modelo de IA e o FFmpeg (LGPL, build compartilhado) na pasta `Recursos` (veja `Montar-Pacote.ps1`).

```powershell
.\Montar-Pacote.ps1 -Saida .\saida
```

Para o instalador: Inno Setup 6 e `.\Montar-Instalador.ps1`.

---
*Newtec Folder Check is a modified version of Video Duplicate Finder by 0x90d, licensed under AGPL-3.0. See LICENSE, MODIFICACOES.md and AVISOS-TERCEIROS.txt.*
