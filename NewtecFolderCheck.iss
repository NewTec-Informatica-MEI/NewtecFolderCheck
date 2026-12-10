; Instalador offline do Newtec Folder Check (Inno Setup 6).
; Instala em "C:\Program Files\Newtec Folder Check". Tudo vai dentro do instalador: programa, IA e ffmpeg.
; Os dados do usuario (configuracoes, banco, log) ficam em %AppData% / %LocalAppData%\NewtecFolderCheck,
; porque a pasta Program Files e somente leitura para o programa.
; Compilar com Montar-Instalador.ps1 (passa /DPastaPacote e /DVersao).

#ifndef PastaPacote
  #error Use Montar-Instalador.ps1 (falta /DPastaPacote=...)
#endif
#ifndef Versao
  #define Versao "4.1.0"
#endif

[Setup]
AppId={{7B6E2D4A-5C1F-4E7B-9A53-2F0C8D1E6A94}
AppName=Newtec Folder Check
AppVersion={#Versao}
AppPublisher=Uilio Duarte (Newtec Informatica MEI)
DefaultDirName={autopf}\Newtec Folder Check
DefaultGroupName=Newtec Folder Check
DisableProgramGroupPage=yes
UninstallDisplayName=Newtec Folder Check
UninstallDisplayIcon={app}\NewtecFolderCheck.exe
SetupIconFile={#SourcePath}\..\VDF-source\VDF.GUI\Assets\icon.ico
OutputDir={#SourcePath}\Saida
OutputBaseFilename=NewtecFolderCheck-Setup-{#Versao}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=commandline
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"; LicenseFile: "{#SourcePath}\Licencas\EULA-pt.txt"
Name: "en"; MessagesFile: "compiler:Default.isl"; LicenseFile: "{#SourcePath}\Licencas\EULA-en.txt"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"; LicenseFile: "{#SourcePath}\Licencas\EULA-es.txt"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourcePath}\..\Contrato\*"; DestDir: "{app}\Contrato"; Flags: ignoreversion
Source: "{#PastaPacote}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Newtec Folder Check"; Filename: "{app}\NewtecFolderCheck.exe"
Name: "{autodesktop}\Newtec Folder Check"; Filename: "{app}\NewtecFolderCheck.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\NewtecFolderCheck.exe"; Description: "{cm:LaunchProgram,Newtec Folder Check}"; Flags: nowait postinstall skipifsilent
