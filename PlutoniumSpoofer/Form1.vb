Option Strict On
Option Explicit On
Option Infer On

Imports System.IO

Public Class Form1
    Private busy As Boolean
    Private ReadOnly adapters As New List(Of AdapterChoice)

    Private Sub Form1_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Text = "bobspoofer"
        ListWriteBox.ForeColor = Color.FromArgb(170, 170, 170)
        MetroSetComboBox1.ForeColor = Color.FromArgb(170, 170, 170)
        MetroSetComboBox1.SelectedItemBackColor = Color.FromArgb(34, 34, 34)
        MetroSetComboBox1.SelectedItemForeColor = Color.FromArgb(170, 170, 170)

        Button3.Text = "Restore"
        Label1.Visible = False
        Button1.Visible = True
        Button3.Visible = True
        MetroSetComboBox1.Visible = True
        RefreshControls()
        Log("Welcome to bobspoofer")

        Try
            adapters.AddRange(AdapterChoice.List())
            For Each adapter In adapters
                MetroSetComboBox1.Items.Add(adapter.ToString())
            Next
            If MetroSetComboBox1.Items.Count = 0 Then Log("No network adapters found.")
        Catch ex As Exception
            Log(ex.Message)
        End Try
    End Sub

    Private Sub RefreshControls()
        Button1.Enabled = Not busy AndAlso MetroSetComboBox1.SelectedIndex >= 0
        Button2.Enabled = Not busy
        Button3.Enabled = Not busy
        MetroSetComboBox1.Enabled = Not busy
    End Sub

    Private Sub Log(message As String)
        ListWriteBox.Items.Add("● " & message)
    End Sub

    Private Sub Button2_Click(sender As Object, e As EventArgs) Handles Button2.Click
        Close()
    End Sub

    Private Sub PreventCloseWhileBusy(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If busy AndAlso e.CloseReason = CloseReason.UserClosing Then e.Cancel = True
    End Sub

    Private Sub AdapterChanged(sender As Object, e As EventArgs) Handles MetroSetComboBox1.SelectedIndexChanged
        RefreshControls()
    End Sub

    Private Async Sub Button1_Click(sender As Object, e As EventArgs) Handles Button1.Click
        Dim index = MetroSetComboBox1.SelectedIndex
        If busy OrElse index < 0 OrElse index >= adapters.Count Then Return
        Dim adapter = adapters(index)
        Await RunOperation(
            Sub(progress) SPOOF.ApplySpoof(adapter, progress),
            "Changes applied. Restart Windows now?")
    End Sub

    Private Async Sub Button3_Click(sender As Object, e As EventArgs) Handles Button3.Click
        Dim selectedFile As String
        Try
            If Not Directory.Exists(StateBackup.DirectoryPath) OrElse
                Not Directory.EnumerateFiles(StateBackup.DirectoryPath, "*.backup").Any() Then
                Log("No dated backups found.")
                Return
            End If

            Using picker As New OpenFileDialog With {
                .Title = "Choose a backup by date and time",
                .InitialDirectory = StateBackup.DirectoryPath,
                .Filter = "bobspoofer backups (*.backup)|*.backup",
                .CheckFileExists = True,
                .RestoreDirectory = True
            }
                If picker.ShowDialog(Me) <> DialogResult.OK Then Return
                selectedFile = picker.FileName
            End Using
        Catch ex As Exception
            Log(ex.Message)
            Return
        End Try

        If MessageBox.Show(Me, "Restore " & Path.GetFileNameWithoutExtension(selectedFile) & "?",
                           Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                           MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Await RunOperation(
            Sub(progress) SPOOF.RestoreBackup(selectedFile, progress),
            "Restore completed. Restart Windows now to apply the saved C: serial?")
    End Sub

    Private Async Function RunOperation(operation As Action(Of IProgress(Of String)), restartPrompt As String) As Task
        busy = True
        RefreshControls()
        Try
            Dim progress As IProgress(Of String) = New Progress(Of String)(AddressOf Log)
            Await Task.Run(Sub() operation(progress))
            Log("Done. A Windows restart may be needed.")
            If MessageBox.Show(Me, restartPrompt, Text, MessageBoxButtons.YesNo,
                               MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.Yes Then
                Using restart = Process.Start(New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") With {
                    .UseShellExecute = False,
                    .CreateNoWindow = True
                })
                End Using
            End If
        Catch ex As Exception
            Log(ex.Message)
            MessageBox.Show(Me, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            busy = False
            RefreshControls()
        End Try
    End Function
End Class
