namespace Bloom.App;

internal enum SetupState
{
    Looking, Missing, Installing, Installed, NeedsSignIn, SigningIn, Ready, Failed, Cancelled,
}
