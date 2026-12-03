Option Strict On
Option Explicit On
Option Infer On

Imports System.IO
Imports System.Threading
Imports Microsoft.Win32

Module SPOOF
    Private Const PendingVolumeKey As String = "SOFTWARE\bobspoofer\VolumeChangePending"

    Friend Sub ApplySpoof(selectedAdapter As AdapterChoice, progress As IProgress(Of String))
        RunExclusive(
            Sub()
                Using pending = Registry.LocalMachine.OpenSubKey(PendingVolumeKey)
                    If pending IsNot Nothing Then
                        Throw New InvalidOperationException("Restart Windows before taking another backup. The C: serial may still show its previous value.")
                    End If
                End Using

                Dim adapter = AdapterChoice.List().Find(Function(item) item.Id = selectedAdapter.Id)
                If adapter Is Nothing Then Throw New InvalidOperationException("The selected adapter is no longer available.")

                StateBackup.EnsureWritable(adapter)
                Dim backup = StateBackup.Capture(adapter).Save()
                progress.Report("Backup saved: " & Path.GetFileNameWithoutExtension(backup))
                Try
                    ChangeVolumeSerial(RANDOMG.generateRandomVolumeId())
                    WriteString(StateBackup.ProductKey, "ProductId", RANDOMG.generateRandomProductID())
                    WriteString(StateBackup.MachineKey, "MachineGuid", RANDOMG.generateRandomMachineGUID())
                    WriteString(StateBackup.NameKey, "ComputerName", RANDOMG.generateRandomMachineName())
                    WriteString(adapter.KeyPath, "NetworkAddress", RANDOMG.generateMacAddress())
                Catch ex As Exception
                    Throw New InvalidOperationException("Changes may be partial. Restore the backup " &
                                                        Path.GetFileNameWithoutExtension(backup) & ". " & ex.Message, ex)
                End Try
            End Sub)
    End Sub

    Friend Sub RestoreBackup(file As String, progress As IProgress(Of String))
        RunExclusive(
            Sub()
                Dim backup = StateBackup.Load(file)
                Dim adapter = backup.ResolveAdapter()
                progress.Report("Restoring: " & Path.GetFileNameWithoutExtension(file))
                Try
                    Try
                        ChangeVolumeSerial(backup.VolumeSerial)
                    Finally
                        backup.RestoreEula()
                    End Try
                    backup.RestoreRegistry(adapter)
                Catch ex As Exception
                    Throw New InvalidOperationException("Restore may be partial. The backup is still available to retry. " & ex.Message, ex)
                End Try
            End Sub)
    End Sub

    Private Sub RunExclusive(action As Action)
        Using gate As New Mutex(False, "Global\bobspoofer.settings")
            Try
                If Not gate.WaitOne(0) Then Throw New InvalidOperationException("Another bobspoofer operation is in progress.")
            Catch ex As AbandonedMutexException
                ' The interrupted process released the lock.
            End Try
            Try
                action()
            Finally
                gate.ReleaseMutex()
            End Try
        End Using
    End Sub

    Private Sub WriteString(path As String, name As String, value As String)
        Using key = Registry.LocalMachine.OpenSubKey(path, writable:=True)
            If key Is Nothing Then Throw New IOException("Missing registry key " & path)
            key.SetValue(name, value, RegistryValueKind.String)
        End Using
    End Sub

    Private Sub ChangeVolumeSerial(serial As String)
        Dim folder = Path.Combine(Path.GetTempPath(), "bobspoofer-" & Guid.NewGuid().ToString("N"))
        Dim executable = Path.Combine(folder, "Volumeid.exe")
        Directory.CreateDirectory(folder)
        Try
            File.WriteAllBytes(executable, My.Resources.Volumeid)
            Using key = Registry.CurrentUser.CreateSubKey(StateBackup.EulaKey)
                key.SetValue("EulaAccepted", 1, RegistryValueKind.DWord)
            End Using

            ' Windows may keep returning the old NTFS serial until a restart.
            Using pending = Registry.LocalMachine.CreateSubKey(PendingVolumeKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile)
                If pending Is Nothing Then Throw New IOException("Cannot record the pending C: serial change.")
            End Using

            Dim info As New ProcessStartInfo(executable, StateBackup.VolumeRoot.Substring(0, 2) & " " & serial) With {
                .UseShellExecute = False,
                .CreateNoWindow = True
            }
            Using worker = Process.Start(info)
                If worker Is Nothing Then Throw New IOException("Could not start VolumeID.")
                If Not worker.WaitForExit(30000) Then
                    If Not worker.HasExited Then worker.Kill()
                    Throw New IOException("VolumeID did not complete in time.")
                End If
                If worker.ExitCode <> 0 Then Throw New IOException("VolumeID exited with code " & worker.ExitCode.ToString() & ".")
            End Using
        Finally
            Try
                File.Delete(executable)
                Directory.Delete(folder)
            Catch ex As IOException
                ' The temporary helper may still be closing.
            Catch ex As UnauthorizedAccessException
                ' Cleanup must not hide the operation result.
            End Try
        End Try
    End Sub
End Module
