@rem Met a jour AudioProtheses depuis GitHub : lance Mettre-a-jour.ps1, console visible, pause a la fin.
@rem Tout tient sur UNE ligne : cmd la lit en entier avant de lancer PowerShell, donc une mise a jour
@rem qui reecrit ce fichier pendant qu il tourne ne peut pas le faire executer a moitie.
@powershell.exe -NoProfile -File "%~dp0Mettre-a-jour.ps1" %* & echo. & pause & exit /b
