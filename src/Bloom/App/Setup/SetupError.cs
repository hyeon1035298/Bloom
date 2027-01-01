using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace Bloom.App;

/// Only these messages, never a response body, process output or exception text, reach the row.
internal sealed class SetupError(string message) : Exception(message)
{
    public static string Check => Tr("도구를 확인하지 못했습니다. 설치 기록을 확인하고 다시 시도하세요.", "Could not check the tool. Check the setup log and try again.");
    public static string Integrity => Tr("설치 파일을 확인하지 못했습니다. 공식 설치 안내를 참고하세요.", "Could not verify the download. Check the official installation guide.");
    public static string System => Tr("이 Windows 버전이나 프로세서는 지원하지 않습니다. 공식 설치 안내를 확인하세요.", "This version of Windows or processor is not supported. Check the official installation guide.");
    public static string Runtime => Tr("실행에 필요한 파일이 없습니다. 관리자에게 Visual C++ 재배포 패키지 설치를 요청하세요.", "Required files are missing. Ask an administrator to install the Visual C++ Redistributable.");
    public static string SignIn => Tr("로그인을 확인하지 못했습니다. 로그인 창을 닫고 다시 시도하세요.", "Could not confirm sign-in. Close the sign-in window and try again.");
    public static string OtherLogin => Tr("다른 로그인이 진행 중입니다. 먼저 열린 창에서 로그인을 마치세요.", "Another sign-in is in progress. Finish it in the open window first.");
    public static string Missing => Tr("실행 파일을 찾을 수 없습니다. 보안 프로그램의 기록과 설치 경로를 확인하세요.", "The tool was not found. Check security software history and the installation path.");
    private static string Blocked => Tr("Windows에서 실행을 차단했습니다. 보안 기록을 확인하거나 관리자에게 문의하세요.", "Windows blocked the tool. Check the security history or contact an administrator.");

    public static string Explain(Exception error) => error switch
    {
        SetupError known => known.Message,
        OperationCanceledException or TimeoutException => Tr("시간이 초과되었습니다. 연결을 확인하고 다시 시도하세요.", "Setup timed out. Check the connection and try again."),
        HttpRequestException { StatusCode: HttpStatusCode.ProxyAuthenticationRequired or HttpStatusCode.Forbidden }
            or HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError }
            => Tr("다운로드가 차단되었습니다. 프록시 설정을 확인하거나 관리자에게 문의하세요.", "Download blocked. Check proxy settings or contact an administrator."),
        HttpRequestException => Tr("다운로드하지 못했습니다. 인터넷 연결을 확인하고 다시 시도하세요.", "Could not download the tool. Check the internet connection and try again."),
        InvalidDataException or JsonException => Integrity,
        FileNotFoundException or Win32Exception { NativeErrorCode: 2 or 3 or 225 or 226 } => Missing,
        UnauthorizedAccessException or Win32Exception { NativeErrorCode: 5 or 577 or 740 or 1260 } => Blocked,
        Win32Exception { NativeErrorCode: 193 or 216 } => System,
        Win32Exception { NativeErrorCode: 126 } => Runtime,
        IOException io when (io.HResult & 0xffff) is 39 or 112 => Tr("디스크 공간이 부족합니다. 공간을 확보하고 다시 시도하세요.", "Not enough disk space. Free up space and try again."),
        IOException => Tr("설치 파일을 저장하지 못했습니다. 폴더 권한과 사용 중인 파일을 확인하세요.", "Could not save the tool. Check folder permissions and files in use."),
        _ => Check,
    };
}
