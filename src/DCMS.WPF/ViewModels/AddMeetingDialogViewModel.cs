using System.Windows;
using System.Windows.Input;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Services;
using Microsoft.EntityFrameworkCore;

namespace DCMS.WPF.ViewModels;

public class AddMeetingDialogViewModel : ViewModelBase
{
    private readonly DCMSDbContext _context;
    private readonly NotificationService _notificationService;
    private Meeting? _existingMeeting;
    private string _title = string.Empty;
    private string _description = string.Empty;
    private DateTime _startDate = DateTime.Today;
    private TimeSpan _startTime = new TimeSpan(9, 0, 0);
    private TimeSpan _endTime = new TimeSpan(10, 0, 0);
    private string _location = string.Empty;
    private string _attendees = string.Empty;
    private RecurrenceType _recurrenceType = RecurrenceType.None;
    private DateTime? _recurrenceEndDate;
    private int? _reminderMinutes = 15;

    public AddMeetingDialogViewModel(DCMSDbContext context, NotificationService notificationService)
    {
        _context = context;
        _notificationService = notificationService;
        SaveCommand = new RelayCommand(ExecuteSave, CanSave);
        CancelCommand = new RelayCommand(ExecuteCancel);
    }

    public bool IsEditMode => _existingMeeting != null;

    public string DialogTitle => IsEditMode ? "تعديل اجتماع" : "إضافة اجتماع جديد";

    private int _meetingTypeIndex = 0;

    public int MeetingTypeIndex
    {
        get => _meetingTypeIndex;
        set => SetProperty(ref _meetingTypeIndex, value);
    }

    public void LoadMeeting(Meeting meeting)
    {
        _existingMeeting = meeting;
        Title = meeting.Title;
        Description = meeting.Description ?? string.Empty;
        StartDate = meeting.StartDateTime.ToLocalTime().Date;
        _startTime = meeting.StartDateTime.ToLocalTime().TimeOfDay;
        _endTime = meeting.EndDateTime.ToLocalTime().TimeOfDay;
        Location = meeting.Location ?? string.Empty;
        Attendees = meeting.Attendees ?? string.Empty;
        MeetingTypeIndex = (int)meeting.MeetingType;
        _recurrenceType = meeting.RecurrenceType;
        RecurrenceEndDate = meeting.RecurrenceEndDate?.ToLocalTime();
        _reminderMinutes = meeting.ReminderMinutesBefore;
        
        OnPropertyChanged(nameof(DialogTitle));
        OnPropertyChanged(nameof(IsEditMode));
    }

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public DateTime StartDate
    {
        get => _startDate;
        set => SetProperty(ref _startDate, value);
    }

    public TimeSpan StartTime
    {
        get => _startTime;
        set => SetProperty(ref _startTime, value);
    }

    public TimeSpan EndTime
    {
        get => _endTime;
        set => SetProperty(ref _endTime, value);
    }

    public string Location
    {
        get => _location;
        set => SetProperty(ref _location, value);
    }

    public string Attendees
    {
        get => _attendees;
        set => SetProperty(ref _attendees, value);
    }

    public RecurrenceType RecurrenceType
    {
        get => _recurrenceType;
        set
        {
            if (SetProperty(ref _recurrenceType, value))
            {
                OnPropertyChanged(nameof(IsRecurring));
            }
        }
    }

    public bool IsRecurring => RecurrenceType != RecurrenceType.None;

    public DateTime? RecurrenceEndDate
    {
        get => _recurrenceEndDate;
        set => SetProperty(ref _recurrenceEndDate, value);
    }

    public int? ReminderMinutes
    {
        get => _reminderMinutes;
        set => SetProperty(ref _reminderMinutes, value);
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public bool DialogResult { get; private set; }

    private bool CanSave(object? parameter)
    {
        return !string.IsNullOrWhiteSpace(Title);
    }

    private async void ExecuteSave(object? parameter)
    {
        try
        {
            if (parameter is not Window window) return;

            // ... (parsing logic)
            var startTimeStr = ((window.FindName("cmbStartTime") as System.Windows.Controls.ComboBox)?.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "09:00";
            var endTimeStr = ((window.FindName("cmbEndTime") as System.Windows.Controls.ComboBox)?.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "10:00";
            
            TimeSpan.TryParse(startTimeStr, out var startTime);
            TimeSpan.TryParse(endTimeStr, out var endTime);

            // Get recurrence
            var recurrenceIndex = ((window.FindName("cmbRecurrence") as System.Windows.Controls.ComboBox)?.SelectedIndex ?? 0);
            var recurrenceType = recurrenceIndex switch
            {
                1 => RecurrenceType.Daily,
                2 => RecurrenceType.Weekly,
                3 => RecurrenceType.Monthly,
                4 => RecurrenceType.Yearly,
                _ => RecurrenceType.None
            };

            // Get recurrence count
            var recurrenceCountIndex = ((window.FindName("cmbRecurrenceCount") as System.Windows.Controls.ComboBox)?.SelectedIndex ?? 0);
            int? recurrenceCount = recurrenceCountIndex switch
            {
                0 => 2,
                1 => 3,
                2 => 4,
                3 => 5,
                4 => 10,
                5 => 20,
                _ => 2
            };

            // Get meeting type
            var meetingTypeIndex = ((window.FindName("cmbMeetingType") as System.Windows.Controls.ComboBox)?.SelectedIndex ?? 0);
            var meetingType = meetingTypeIndex switch
            {
                0 => MeetingType.Meeting,
                1 => MeetingType.Online,
                2 => MeetingType.Travel,
                3 => MeetingType.PublicHoliday,
                _ => MeetingType.Meeting
            };

            // Get reminder
            var reminderIndex = ((window.FindName("cmbReminder") as System.Windows.Controls.ComboBox)?.SelectedIndex ?? 1);
            int? reminderMinutes = reminderIndex switch
            {
                0 => 5,
                1 => 15,
                2 => 30,
                3 => 60,
                _ => null
            };

            var startDateTime = DateTime.SpecifyKind(
                StartDate.Add(startTime),
                DateTimeKind.Utc);

            var endDateTime = DateTime.SpecifyKind(
                StartDate.Add(endTime),
                DateTimeKind.Utc);

            // Check for conflicts
            var currentMeetingId = _existingMeeting?.Id ?? 0;
            var hasConflict = await _context.Meetings.AnyAsync(m => 
                m.Id != currentMeetingId &&
                m.StartDateTime < endDateTime && 
                startDateTime < m.EndDateTime);

            if (hasConflict)
            {
                MessageBox.Show($"يوجد اجتماع آخر في نفس التوقيت ({startDateTime:HH:mm} - {endDateTime:HH:mm})", "تعارض في المواعيد", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string notificationMessage;
            if (IsEditMode && _existingMeeting != null)
            {
                // Update existing meeting
                _existingMeeting.Title = Title;
                _existingMeeting.Description = Description;
                _existingMeeting.StartDateTime = startDateTime;
                _existingMeeting.EndDateTime = endDateTime;
                _existingMeeting.Location = Location;
                _existingMeeting.Attendees = Attendees;
                _existingMeeting.MeetingType = meetingType;
                _existingMeeting.IsRecurring = recurrenceType != RecurrenceType.None;
                _existingMeeting.RecurrenceType = recurrenceType;
                _existingMeeting.RecurrenceCount = recurrenceCount;
                _existingMeeting.RecurrenceEndDate = RecurrenceEndDate.HasValue 
                    ? DateTime.SpecifyKind(RecurrenceEndDate.Value, DateTimeKind.Utc) 
                    : null;
                _existingMeeting.ReminderMinutesBefore = reminderMinutes;
                _existingMeeting.IsNotificationSent = false;
                
                notificationMessage = $"تم تحديث الاجتماع: {Title}";
            }
            else
            {
                // Add new meeting
                var meeting = new Meeting
                {
                    Title = Title,
                    Description = Description,
                    StartDateTime = startDateTime,
                    EndDateTime = endDateTime,
                    Location = Location,
                    Attendees = Attendees,
                    MeetingType = meetingType,
                    IsRecurring = recurrenceType != RecurrenceType.None,
                    RecurrenceType = recurrenceType,
                    RecurrenceCount = recurrenceCount,
                    RecurrenceEndDate = RecurrenceEndDate.HasValue 
                        ? DateTime.SpecifyKind(RecurrenceEndDate.Value, DateTimeKind.Utc) 
                        : null,
                    ReminderMinutesBefore = reminderMinutes,
                    IsNotificationSent = false
                };

                _context.Meetings.Add(meeting);
                notificationMessage = $"تم إضافة اجتماع جديد: {Title} ({startDateTime.ToLocalTime():dd/MM HH:mm})";
            }

            await _context.SaveChangesAsync();
            
            // Send notification
            await _notificationService.AddNotification(notificationMessage, null, NotificationType.Success);

            DialogResult = true;
            window.Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في حفظ الاجتماع: {ex.Message}", "خطأ",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExecuteCancel(object? parameter)
    {
        DialogResult = false;
        CloseWindow(parameter);
    }

    private void CloseWindow(object? parameter)
    {
        if (parameter is Window window)
        {
            window.Close();
        }
    }
}
