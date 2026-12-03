Option Strict On
Option Explicit On
Option Infer On

Imports System.ComponentModel
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

Friend NotInheritable Class StateBackup
    Friend Const ProductKey As String = "SOFTWARE\Microsoft\Windows NT\CurrentVersion"
    Friend Const MachineKey As String = "SOFTWARE\Microsoft\Cryptography"
    Friend Const NameKey As String = "SYSTEM\CurrentControlSet\Control\ComputerName\ComputerName"
    Friend Const AdapterKey As String = "SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}"
    Friend Const EulaKey As String = "Software\Sysinternals\VolumeID"
    Friend Const VolumeRoot As String = "C:\"

    Private Const BackupVersion As Integer = 1
    Private ReadOnly volumeName As String
    Private ReadOnly adapterId As Guid
    Private ReadOnly values As RegistryValue()
    Friend ReadOnly VolumeSerial As String

    Private Sub New(volumeName As String, volumeSerial As String, adapterId As Guid, values As RegistryValue())
        Me.volumeName = volumeName
        Me.VolumeSerial = volumeSerial
        Me.adapterId = adapterId
        Me.values = values
    End Sub

    Friend Shared ReadOnly Property DirectoryPath As String
        Get
            Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bobspoofer", "Backups")
        End Get
    End Property

    Friend Shared Function Capture(adapter As AdapterChoice) As StateBackup
        Dim serial As UInteger
        Dim maximumLength As UInteger
        Dim flags As UInteger
        Dim disk As String = ReadVolumeName()
        If Not GetVolumeInformation(VolumeRoot, Nothing, 0UI, serial, maximumLength, flags, Nothing, 0UI) Then
            Throw New Win32Exception(Marshal.GetLastWin32Error())
        End If
        Dim hex = serial.ToString("X8", CultureInfo.InvariantCulture)
        Return New StateBackup(disk, hex.Insert(4, "-"), adapter.Id, {
            RegistryValue.Capture(Registry.LocalMachine, ProductKey, "ProductId"),
            RegistryValue.Capture(Registry.LocalMachine, MachineKey, "MachineGuid"),
            RegistryValue.Capture(Registry.LocalMachine, NameKey, "ComputerName"),
            RegistryValue.Capture(Registry.LocalMachine, adapter.KeyPath, "NetworkAddress"),
            RegistryValue.Capture(Registry.CurrentUser, EulaKey, "EulaAccepted", True)
        })
    End Function

    Friend Function Save() As String
        Directory.CreateDirectory(DirectoryPath)
        Dim timestamp = DateTime.Now
        Dim finalPath = Path.Combine(DirectoryPath, timestamp.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) & ".backup")
        If File.Exists(finalPath) OrElse File.Exists(finalPath & ".tmp") Then
            finalPath = Path.Combine(DirectoryPath, timestamp.ToString("yyyy-MM-dd HH-mm-ss-fffffff", CultureInfo.InvariantCulture) & ".backup")
        End If
        Dim temporary = finalPath & ".tmp"
        Dim encrypted As Byte()
        Using buffer As New MemoryStream(), writer As New BinaryWriter(buffer)
            writer.Write(BackupVersion)
            writer.Write(volumeName)
            writer.Write(VolumeSerial)
            writer.Write(adapterId.ToString("D"))
            For Each value In values
                value.Write(writer)
            Next
            writer.Flush()
            encrypted = ProtectedData.Protect(buffer.ToArray(), Nothing, DataProtectionScope.CurrentUser)
        End Using

        Using output As New FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)
            output.Write(encrypted, 0, encrypted.Length)
            output.Flush(True)
        End Using
        File.Move(temporary, finalPath)
        ' Verify the saved file can be read and decrypted before the caller changes anything.
        Load(finalPath)
        Return finalPath
    End Function

    Friend Shared Function Load(file As String) As StateBackup
        Dim encrypted As Byte()
        Using input As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)
            If input.Length = 0 OrElse input.Length > 65536 Then Throw New InvalidDataException("Invalid backup size.")
            Using reader As New BinaryReader(input)
                encrypted = reader.ReadBytes(CInt(input.Length))
            End Using
        End Using
        Dim data = ProtectedData.Unprotect(encrypted, Nothing, DataProtectionScope.CurrentUser)
        Using buffer As New MemoryStream(data), reader As New BinaryReader(buffer)
            If reader.ReadInt32() <> BackupVersion Then Throw New InvalidDataException("Unsupported backup version.")
            Dim disk = reader.ReadString()
            Dim serial = reader.ReadString()
            If Not Regex.IsMatch(serial, "\A[0-9A-F]{4}-[0-9A-F]{4}\z") Then
                Throw New InvalidDataException("Invalid volume serial in backup.")
            End If
            Dim id = Guid.Parse(reader.ReadString())
            Dim savedValues(4) As RegistryValue
            For index As Integer = 0 To savedValues.Length - 1
                savedValues(index) = RegistryValue.Read(reader)
            Next
            If buffer.Position <> buffer.Length Then Throw New InvalidDataException("Unexpected backup data.")
            Return New StateBackup(disk, serial, id, savedValues)
        End Using
    End Function

    Friend Function ResolveAdapter() As AdapterChoice
        If Not String.Equals(volumeName, ReadVolumeName(), StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("The C: volume does not match the backup.")
        End If
        Dim adapter = AdapterChoice.List().Find(Function(item) item.Id = adapterId)
        If adapter Is Nothing Then Throw New InvalidOperationException("The network adapter from this backup is unavailable.")
        EnsureWritable(adapter)
        Return adapter
    End Function

    Friend Shared Sub EnsureWritable(adapter As AdapterChoice)
        For Each target In {ProductKey, MachineKey, NameKey, adapter.KeyPath}
            Using key = Registry.LocalMachine.OpenSubKey(target, writable:=True)
                If key Is Nothing Then Throw New IOException("Cannot write registry key " & target)
            End Using
        Next
    End Sub

    Friend Sub RestoreRegistry(adapter As AdapterChoice)
        values(0).Restore(Registry.LocalMachine, ProductKey, "ProductId")
        values(1).Restore(Registry.LocalMachine, MachineKey, "MachineGuid")
        values(2).Restore(Registry.LocalMachine, NameKey, "ComputerName")
        values(3).Restore(Registry.LocalMachine, adapter.KeyPath, "NetworkAddress")
    End Sub

    Friend Sub RestoreEula()
        values(4).Restore(Registry.CurrentUser, EulaKey, "EulaAccepted", True)
    End Sub

    Private Shared Function ReadVolumeName() As String
        Dim name As New StringBuilder(128)
        If Not GetVolumeNameForVolumeMountPoint(VolumeRoot, name, CUInt(name.Capacity)) Then
            Throw New Win32Exception(Marshal.GetLastWin32Error())
        End If
        Return name.ToString()
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function GetVolumeNameForVolumeMountPoint(root As String, name As StringBuilder, length As UInteger) As Boolean
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Shared Function GetVolumeInformation(root As String, label As StringBuilder, labelLength As UInteger,
                                                 ByRef serial As UInteger, ByRef maximumLength As UInteger, ByRef flags As UInteger,
                                                 fileSystem As StringBuilder, fileSystemLength As UInteger) As Boolean
    End Function

    Private NotInheritable Class RegistryValue
        Private ReadOnly kind As RegistryValueKind
        Private ReadOnly value As Object

        Private Sub New(kind As RegistryValueKind, value As Object)
            Me.kind = kind
            Me.value = value
        End Sub

        Friend Shared Function Capture(hive As RegistryKey, path As String, name As String, Optional keyMayBeMissing As Boolean = False) As RegistryValue
            Using key = hive.OpenSubKey(path)
                If key Is Nothing AndAlso Not keyMayBeMissing Then Throw New IOException("Missing registry key " & path)
                If key Is Nothing OrElse Not key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase) Then
                    Return New RegistryValue(RegistryValueKind.Unknown, Nothing)
                End If
                Dim kind = key.GetValueKind(name)
                If kind = RegistryValueKind.Unknown Then Throw New InvalidDataException("Unknown registry type for " & name)
                Return New RegistryValue(kind, key.GetValue(name, Nothing, RegistryValueOptions.DoNotExpandEnvironmentNames))
            End Using
        End Function

        Friend Sub Write(writer As BinaryWriter)
            writer.Write(CInt(kind))
            Select Case kind
                Case RegistryValueKind.Unknown
                Case RegistryValueKind.String, RegistryValueKind.ExpandString
                    writer.Write(DirectCast(value, String))
                Case RegistryValueKind.DWord
                    writer.Write(CInt(value))
                Case Else
                    Throw New InvalidDataException("The backup cannot preserve registry type " & kind.ToString() & ".")
            End Select
        End Sub

        Friend Shared Function Read(reader As BinaryReader) As RegistryValue
            Dim kind = CType(reader.ReadInt32(), RegistryValueKind)
            Select Case kind
                Case RegistryValueKind.Unknown
                    Return New RegistryValue(kind, Nothing)
                Case RegistryValueKind.String, RegistryValueKind.ExpandString
                    Return New RegistryValue(kind, reader.ReadString())
                Case RegistryValueKind.DWord
                    Return New RegistryValue(kind, reader.ReadInt32())
                Case Else
                    Throw New InvalidDataException("Unsupported registry type in backup.")
            End Select
        End Function

        Friend Sub Restore(hive As RegistryKey, path As String, name As String, Optional keyMayBeCreated As Boolean = False)
            If kind = RegistryValueKind.Unknown Then
                Using key = hive.OpenSubKey(path, writable:=True)
                    If key Is Nothing AndAlso Not keyMayBeCreated Then Throw New IOException("Cannot write registry key " & path)
                    If key IsNot Nothing Then key.DeleteValue(name, throwOnMissingValue:=False)
                End Using
            Else
                Using key = If(keyMayBeCreated, hive.CreateSubKey(path), hive.OpenSubKey(path, writable:=True))
                    If key Is Nothing Then Throw New IOException("Cannot open registry key " & path)
                    key.SetValue(name, value, kind)
                End Using
            End If

            Dim restored = Capture(hive, path, name, keyMayBeCreated)
            If restored.kind <> kind OrElse Not Object.Equals(restored.value, value) Then
                Throw New IOException("Could not verify the restored registry value " & name & ".")
            End If
        End Sub
    End Class
End Class

Friend NotInheritable Class AdapterChoice
    Friend ReadOnly Id As Guid
    Friend ReadOnly KeyPath As String
    Private ReadOnly label As String

    Private Sub New(id As Guid, keyPath As String, label As String)
        Me.Id = id
        Me.KeyPath = keyPath
        Me.label = label
    End Sub

    Public Overrides Function ToString() As String
        Return label
    End Function

    Friend Shared Function List() As List(Of AdapterChoice)
        Dim adapters As New List(Of AdapterChoice)
        Using root = Registry.LocalMachine.OpenSubKey(StateBackup.AdapterKey)
            If root Is Nothing Then Throw New IOException("Cannot open the network adapter list.")
            For Each name In root.GetSubKeyNames().OrderBy(Function(entry) entry, StringComparer.Ordinal)
                If Not Regex.IsMatch(name, "\A[0-9]{4}\z") Then Continue For

                Using key = root.OpenSubKey(name)
                    If key Is Nothing Then Continue For
                    Dim id As Guid
                    If Not Guid.TryParse(TryCast(key.GetValue("NetCfgInstanceId"), String), id) Then Continue For
                    Dim description = TryCast(key.GetValue("DriverDesc"), String)
                    If String.IsNullOrWhiteSpace(description) Then Continue For
                    adapters.Add(New AdapterChoice(id, StateBackup.AdapterKey & "\" & name, "(" & name & ") " & description))
                End Using
            Next
        End Using
        Return adapters
    End Function
End Class
