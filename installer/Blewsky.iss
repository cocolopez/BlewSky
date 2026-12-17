; Instalador de Blewsky (Inno Setup 6). Se compila desde GitHub Actions:
;   ISCC /DAppVersion=0.2.0 /DSourceDir=<carpeta publish> /DOutDir=<salida> Blewsky.iss
#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#ifndef OutDir
  #define OutDir "..\dist"
#endif

[Setup]
AppId={{B7E1C0A2-5D3F-4B7A-9C11-2E6B1B1A0F5D}
AppName=Blewsky
AppVersion={#AppVersion}
AppVerName=Blewsky {#AppVersion}
AppPublisher=Blewsky
DefaultDirName={autopf}\Blewsky
DefaultGroupName=Blewsky
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\Blewsky.exe
SetupIconFile=icon.ico
OutputDir={#OutDir}
OutputBaseFilename=Blewsky-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
WizardStyle=modern
InfoBeforeFile=aviso.rtf
AppPublisherURL=https://github.com/cocolopez/BlewSky
AppSupportURL=https://github.com/cocolopez/BlewSky
AppUpdatesURL=https://github.com/cocolopez/BlewSky/releases
AppCopyright=Blewsky
AppComments=Planificación 3D de implantes
WizardSizePercent=112,112
DisableWelcomePage=no
DisableReadyPage=no
UsePreviousAppDir=yes
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Instalador de Blewsky
UninstallDisplayName=Blewsky - planificación 3D de implantes
ShowLanguageDialog=no
SetupMutex=BlewskySetupMutex
CloseApplications=yes
DisableDirPage=no
WizardImageFile=wizard.bmp,wizard@2x.bmp
WizardSmallImageFile=wizard-small.bmp,wizard-small@2x.bmp

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Messages]
spanish.WelcomeLabel1=Bienvenido a Blewsky
spanish.WelcomeLabel2=Este asistente instalará Blewsky [version] en tu equipo.%n%nBlewsky es un programa de planificación 3D de implantes dentales: visor DICOM, panorámica, nervio dentario, catálogo de implantes y guías quirúrgicas.%n%nSe recomienda cerrar las demás aplicaciones antes de continuar.
spanish.FinishedHeadingLabel=Blewsky está instalado
spanish.FinishedLabel=Ya podés abrir Blewsky. Recordá revisar siempre la planificación antes de usarla en un paciente.
spanish.InfoBeforeLabel=Leé este aviso antes de continuar.
spanish.InfoBeforeClickLabel=Cuando hayas leído el aviso, hacé clic en Siguiente.

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Blewsky"; Filename: "{app}\Blewsky.exe"
Name: "{group}\Desinstalar Blewsky"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Blewsky"; Filename: "{app}\Blewsky.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Blewsky.exe"; Description: "Abrir Blewsky"; Flags: nowait postinstall skipifsilent

[Code]
// Títulos con el azul de la marca (#0B4FA8). Los colores de Delphi van en orden BGR.
procedure InitializeWizard();
begin
  WizardForm.WelcomeLabel1.Font.Color := $A84F0B;
  WizardForm.FinishedHeadingLabel.Font.Color := $A84F0B;
  WizardForm.PageNameLabel.Font.Color := $A84F0B;
end;
