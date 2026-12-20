using System.Windows.Threading;
using FloatDesk.Infrastructure.Diagnostics;

namespace FloatDesk.App;

public partial class App
{
    private FileLogger? _fatalDiagnostics;
    private void AttachDiagnosticHandlers()
    {
        _fatalDiagnostics=new FileLogger(new AppDataPaths().Logs);
        DispatcherUnhandledException+=OnDiagnosticDispatcherException;AppDomain.CurrentDomain.UnhandledException+=OnDiagnosticDomainException;TaskScheduler.UnobservedTaskException+=OnDiagnosticTaskException;
    }
    private void OnDiagnosticDispatcherException(object sender,DispatcherUnhandledExceptionEventArgs args)=>RecordFatal("application.dispatcher.failed",args.Exception);
    private void OnDiagnosticDomainException(object sender,UnhandledExceptionEventArgs args){if(args.ExceptionObject is Exception error)RecordFatal("application.domain.failed",error);}
    private void OnDiagnosticTaskException(object? sender,UnobservedTaskExceptionEventArgs args)=>RecordFatal("application.task.failed",args.Exception);
    private void RecordFatal(string name,Exception error)
    { try{_fatalDiagnostics?.WriteExceptionAsync(name,error,"Application").GetAwaiter().GetResult();}catch{ } }
    private void DetachDiagnosticHandlers()
    {
        DispatcherUnhandledException-=OnDiagnosticDispatcherException;AppDomain.CurrentDomain.UnhandledException-=OnDiagnosticDomainException;TaskScheduler.UnobservedTaskException-=OnDiagnosticTaskException;_fatalDiagnostics?.Dispose();_fatalDiagnostics=null;
    }
}
