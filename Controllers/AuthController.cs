using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Auth;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext dbContext,
        IAuditService auditService,
        IConfiguration configuration,
        IMemoryCache cache,
        IEmailService emailService,
        INotificationDispatcher notificationDispatcher,
        ILogger<AuthController> logger) : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly SignInManager<ApplicationUser> _signInManager = signInManager;
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IAuditService _auditService = auditService;
        private readonly IConfiguration _configuration = configuration;
        private readonly IMemoryCache _cache = cache;
        private readonly IEmailService _emailService = emailService;
        private readonly ILogger<AuthController> _logger = logger;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;


        // ---------------------------------------------------------
        // REGISTER
        // it will try to register the user and if successful, it will automatically log the user in.
        // also it will assign the user to the "Guest" role by default.
        // ---------------------------------------------------------

        [HttpPost("register")]
        public async Task<IActionResult> Register(RegisterRequestDto request)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.FullName) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password) || string.IsNullOrWhiteSpace(request.ConfirmPassword))
            {
                return BadRequest(new
                {
                    message = "Full Name, Email, and Password are required."
                });
            }
            if (string.Equals(request.Password, request.ConfirmPassword) is false)
            {
                return BadRequest(new
                {
                    message = "Password and Confirm Password do not match."
                });

            }

            if (!request.AcceptTerms)
            {
                return BadRequest(new
                {
                    message = "You must accept the terms and conditions to register."
                });
            }


            var existingUser = await _userManager.FindByEmailAsync(request.Email);
            if (existingUser is not null)
            {
                return Conflict(new
                {
                    message = "An Account with this Email already exists."
                });
            }


            var user = new ApplicationUser
            {
                FullName = request.FullName,
                UserName = request.Email,
                Email = request.Email,
                CreatedAt = DateTime.UtcNow
            };

            var result = await _userManager.CreateAsync(user, request.Password);

            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    message = "Registration failed.",
                    errors = result.Errors.Select(error => new
                    {
                        code = error.Code,
                        description = error.Description
                    })
                });
            }

            var roleResult = await _userManager.AddToRoleAsync(user, Roles.Guest);
            if (!roleResult.Succeeded)
            {
                return BadRequest(new
                {
                    message = "Failed to assign role to the user.",
                    errors = roleResult.Errors.Select(error => new
                    {
                        code = error.Code,
                        description = error.Description
                    })
                });

            }

            // Automatically link any prior walk-in/guest bookings created with this email before account registration
            var normalizedEmail = user.Email?.Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(normalizedEmail))
            {
                var orphanWalkInBookings = await _dbContext.Bookings
                    .Where(b => b.GuestEmail.ToLower() == normalizedEmail &&
                                b.BookingSource != "Website" &&
                                b.UserId != user.Id)
                    .ToListAsync();

                if (orphanWalkInBookings.Count > 0)
                {
                    foreach (var ob in orphanWalkInBookings)
                    {
                        ob.UserId = user.Id;
                    }
                    await _dbContext.SaveChangesAsync();
                }
            }

            // Automatically log the newly registered user in.
            var signInResult = await _signInManager.PasswordSignInAsync(
                user,
                request.Password,
                isPersistent: false,
                lockoutOnFailure: false
            );

            if (!signInResult.Succeeded)
            {
                return StatusCode(500, new
                {
                    message = "Account was created, but automatic login failed."
                });
            }

            await UpdateLastLoginAsync(user.Id);

            await _auditService.LogAsync(
                action: "Register",
                category: "Authentication",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"User '{user.FullName}' registered with email {user.Email}",
                actorEmail: user.Email,
                actorName: user.FullName,
                actorId: user.Id
            );

            return Ok(new
            {
                message = "Registration successful.",
                user = new
                {
                    id = user.Id,
                    fullName = user.FullName,
                    email = user.Email
                }
            });

        }

        // ---------------------------------------------------------
        // NORMAL EMAIL/PASSWORD LOGIN
        // ---------------------------------------------------------

        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginRequestDto request)
        {
            if (
                request is null ||
                string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.Password)
            )
            {
                return BadRequest(new
                {
                    message = "Email and password are required."
                });
            }

            ApplicationUser? user = null;

            user = await _userManager.FindByEmailAsync(
                request.Email
            );


            if (user is null)
            {
                return Unauthorized(new
                {
                    message = "Invalid email "
                });
            }

            var result = await _signInManager.PasswordSignInAsync(
                user,
                request.Password,
                request.RememberMe,
                //for security reasons, we will lock the user out after 5 failed attempts for 5 minutes
                lockoutOnFailure: true
            );

            if (result.RequiresTwoFactor)
            {
                var twoFactorCode = Random.Shared.Next(100000, 999999).ToString();
                var cacheKey = $"login_2fa_{user.Id}";
                _cache.Set(cacheKey, twoFactorCode, TimeSpan.FromMinutes(10));

                try
                {
                    await _emailService.SendVerificationCodeAsync(user.Email!, twoFactorCode);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send 2FA email via MailKit to {Email}", user.Email);
                    return StatusCode(500, new
                    {
                        message = "Two-factor verification code could not be sent. Please ensure SMTP credentials are configured in appsettings.json."
                    });
                }

                await _auditService.LogAsync(
                    action: "LoginRequires2FA",
                    category: "Authentication",
                    entityName: "ApplicationUser",
                    entityId: user.Id,
                    details: $"Two-factor challenge issued for user '{user.FullName}'",
                    actorEmail: user.Email,
                    actorName: user.FullName,
                    actorId: user.Id
                );

                return Ok(new
                {
                    requiresTwoFactor = true,
                    userId = user.Id,
                    email = user.Email,
                    maskedEmail = MaskEmail(user.Email),
                    message = "Two-factor authentication code sent to your email."
                });
            }

            if (result.Succeeded)
            {
                await UpdateLastLoginAsync(user.Id);

                await _auditService.LogAsync(
                    action: "LoginSuccess",
                    category: "Authentication",
                    entityName: "ApplicationUser",
                    entityId: user.Id,
                    details: $"User '{user.FullName}' logged in successfully",
                    actorEmail: user.Email,
                    actorName: user.FullName,
                    actorId: user.Id
                );

                return Ok(new
                {
                    message = "Login successful."
                });
            }

            await _auditService.LogAsync(
                action: "LoginFailed",
                category: "Authentication",
                entityName: "ApplicationUser",
                entityId: user?.Id,
                details: $"Failed login attempt for email {request.Email} (LockedOut: {result.IsLockedOut}, NotAllowed: {result.IsNotAllowed})",
                actorEmail: request.Email,
                actorName: user?.FullName ?? request.Email,
                actorId: user?.Id
            );

            if (result.IsLockedOut)
            {
                return Unauthorized(new
                {
                    message = "Your account is temporarily locked. Please try again later."
                });
            }

            if (result.IsNotAllowed)
            {
                return Unauthorized(new
                {
                    message = "You are not allowed to log in."
                });
            }

            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        public sealed class TwoFactorLoginRequestDto
        {
            public string UserId { get; set; } = string.Empty;
            public string Code { get; set; } = string.Empty;
            public bool RememberMe { get; set; }
        }

        [HttpPost("login-2fa")]
        public async Task<IActionResult> TwoFactorLogin([FromBody] TwoFactorLoginRequestDto request)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.Code))
            {
                return BadRequest(new { message = "User ID and 6-digit verification code are required." });
            }

            var user = await _userManager.FindByIdAsync(request.UserId);
            if (user is null)
            {
                return Unauthorized(new { message = "Invalid login session." });
            }

            var cacheKey = $"login_2fa_{user.Id}";
            if (!_cache.TryGetValue(cacheKey, out string? expectedCode) || expectedCode != request.Code.Trim())
            {
                return BadRequest(new { message = "Invalid or expired two-factor code. Please try again." });
            }

            // Sign in the user with cookies
            await _signInManager.SignInAsync(user, isPersistent: request.RememberMe);
            _cache.Remove(cacheKey);

            await UpdateLastLoginAsync(user.Id);

            await _auditService.LogAsync(
                action: "Login2FASuccess",
                category: "Authentication",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"User '{user.FullName}' completed two-factor sign in",
                actorEmail: user.Email,
                actorName: user.FullName,
                actorId: user.Id
            );

            return Ok(new
            {
                message = "Two-factor sign in successful.",
                succeeded = true
            });
        }

        public sealed class ResendTwoFactorRequestDto
        {
            public string UserId { get; set; } = string.Empty;
        }

        [HttpPost("resend-2fa")]
        public async Task<IActionResult> ResendTwoFactorCode([FromBody] ResendTwoFactorRequestDto request)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.UserId))
            {
                return BadRequest(new { message = "User ID is required." });
            }

            var user = await _userManager.FindByIdAsync(request.UserId);
            if (user is null)
            {
                return Unauthorized(new { message = "Invalid user session." });
            }

            var twoFactorCode = Random.Shared.Next(100000, 999999).ToString();
            var cacheKey = $"login_2fa_{user.Id}";
            _cache.Set(cacheKey, twoFactorCode, TimeSpan.FromMinutes(10));

            try
            {
                await _emailService.SendVerificationCodeAsync(user.Email!, twoFactorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send new 2FA email via MailKit to {Email}", user.Email);
                return StatusCode(500, new
                {
                    message = "Failed to send new verification code. Please check SMTP configuration in appsettings.json."
                });
            }

            return Ok(new
            {
                success = true,
                message = "New two-factor verification code sent to your email."
            });
        }

        private static string MaskEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return string.Empty;
            var parts = email.Split('@');
            if (parts.Length != 2) return email;
            var name = parts[0];
            var domain = parts[1];
            var maskedName = name.Length <= 2 ? name + "***" : $"{name[0]}***{name[^1]}";
            return $"{maskedName}@{domain}";
        }
        // ---------------------------------------------------------
        // START EXTERNAL LOGIN
        //
        // GET:
        // /api/auth/external/google
        // /api/auth/external/facebook
        // /api/auth/external/linkedin
        // /api/auth/external/github
        // ---------------------------------------------------------

        [AllowAnonymous]
        [HttpGet("external/{provider}")]
        public IActionResult ExternalLogin(
            string provider,
            [FromQuery] bool rememberMe = false
        )
        {
            var scheme =
                NormalizeProviderScheme(provider);

            if (scheme is null)
            {
                return BadRequest(new
                {
                    message =
                        "Unsupported external login provider."
                });
            }

            var redirectUri =
                rememberMe
                    ? "/api/auth/external-callback?rememberMe=true"
                    : "/api/auth/external-callback";

            var properties =
                _signInManager.ConfigureExternalAuthenticationProperties(
                    scheme,
                    redirectUri
                );

            return Challenge(
                properties,
                scheme
            );
        }


        // ---------------------------------------------------------
        // EXTERNAL LOGIN CALLBACK
        //
        // The OAuth provider redirects here after successful
        // authentication.
        // ---------------------------------------------------------

        [AllowAnonymous]
        [HttpGet("external-callback")]
        public async Task<IActionResult> ExternalCallback(
            [FromQuery] bool rememberMe = false
        )
        {
            var info =
                await _signInManager.GetExternalLoginInfoAsync();

            if (info is null)
            {
                return ExternalLoginFailure(
                    "The external login information could not be read."
                );
            }

            var provider =
                info.LoginProvider;

            var providerKey =
                info.ProviderKey;

            var email =
                info.Principal.FindFirstValue(
                    ClaimTypes.Email
                );

            var fullName =
                info.Principal.FindFirstValue(
                    ClaimTypes.Name
                );

            var profilePicture =
                GetProfilePicture(
                    info.Principal
                );

            if (string.IsNullOrWhiteSpace(email))
            {
                await _signInManager.SignOutAsync();

                return ExternalLoginFailure(
                    $"The {provider} account did not provide an email address. " +
                    "Please make sure email permission is enabled."
                );
            }

            // -----------------------------------------------------
            // STEP 1:
            // Does this exact Google/Facebook/etc login already
            // belong to a Velora account?
            // -----------------------------------------------------

            var user =
                await _userManager.FindByLoginAsync(
                    provider,
                    providerKey
                );

            if (user is not null)
            {
                var isGoogle = provider.Equals("Google", StringComparison.OrdinalIgnoreCase);
                var emailMatches = !string.IsNullOrWhiteSpace(email) && string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
                if ((isGoogle || emailMatches) && !user.EmailConfirmed)
                {
                    user.EmailConfirmed = true;
                    await _userManager.UpdateAsync(user);
                }

                await _signInManager.SignInAsync(
                    user,
                    isPersistent: rememberMe
                );

                await UpdateLastLoginAsync(user.Id);
                await LogExternalLoginSuccessAsync(user, provider, "Existing linked external login");

                return RedirectToFrontend();
            }


            // -----------------------------------------------------
            // STEP 2:
            // Does a Velora account already exist with this email?
            // -----------------------------------------------------

            user =
                await _userManager.FindByEmailAsync(
                    email
                );

            if (user is not null)
            {
                // -------------------------------------------------
                // We automatically link the provider to the
                // existing account.
                //
                // This means:
                //
                // existing password account
                // +
                // same verified social email
                // =
                // one Velora account with multiple login methods.
                // -------------------------------------------------

                var existingLogins =
                    await _userManager.GetLoginsAsync(user);

                var alreadyLinked =
                    existingLogins.Any(
                        login =>
                            login.LoginProvider == provider &&
                            login.ProviderKey == providerKey
                    );

                if (!alreadyLinked)
                {
                    var addLoginResult =
                        await _userManager.AddLoginAsync(
                            user,
                            new UserLoginInfo(
                                provider,
                                providerKey,
                                provider
                            )
                        );

                    if (!addLoginResult.Succeeded)
                    {
                        await _signInManager.SignOutAsync();

                        return ExternalLoginFailure(
                            "The social account could not be linked."
                        );
                    }
                }

                // Update profile data if the provider has a
                // picture and our account doesn't already have one.
                var profileChanged = false;

                if (
                    !string.IsNullOrWhiteSpace(profilePicture) &&
                    string.IsNullOrWhiteSpace(
                        user.ProfilePictureUrl
                    )
                )
                {
                    user.ProfilePictureUrl =
                        profilePicture;

                    profileChanged = true;
                }

                if (
                    string.IsNullOrWhiteSpace(user.FullName) &&
                    !string.IsNullOrWhiteSpace(fullName)
                )
                {
                    user.FullName = fullName;
                    profileChanged = true;
                }

                var isGoogle = provider.Equals("Google", StringComparison.OrdinalIgnoreCase);
                var emailMatches = !string.IsNullOrWhiteSpace(email) && string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
                if ((isGoogle || emailMatches) && !user.EmailConfirmed)
                {
                    user.EmailConfirmed = true;
                    profileChanged = true;
                }

                if (profileChanged)
                {
                    await _userManager.UpdateAsync(user);
                }

                await _signInManager.SignInAsync(
                    user,
                    isPersistent: rememberMe
                );

                await UpdateLastLoginAsync(user.Id);
                await LogExternalLoginSuccessAsync(user, provider, "Auto-linked and signed in via email match");

                return RedirectToFrontend();
            }


            // -----------------------------------------------------
            // STEP 3:
            // No account exists.
            //
            // Create a new Velora Guest account.
            // -----------------------------------------------------

            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName =
                    string.IsNullOrWhiteSpace(fullName)
                        ? email.Split('@')[0]
                        : fullName,
                ProfilePictureUrl =
                    profilePicture,
                CreatedAt = DateTime.UtcNow
            };

            var createResult =
                await _userManager.CreateAsync(user);

            if (!createResult.Succeeded)
            {
                await _signInManager.SignOutAsync();

                return ExternalLoginFailure(
                    "Your Velora account could not be created."
                );
            }


            // -----------------------------------------------------
            // Assign Guest role
            // -----------------------------------------------------

            var roleResult =
                await _userManager.AddToRoleAsync(
                    user,
                    Roles.Guest
                );

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                await _signInManager.SignOutAsync();

                return ExternalLoginFailure(
                    "Your account was created but the Guest role could not be assigned."
                );
            }


            // -----------------------------------------------------
            // Link external provider
            // -----------------------------------------------------

            var loginResult =
                await _userManager.AddLoginAsync(
                    user,
                    new UserLoginInfo(
                        provider,
                        providerKey,
                        provider
                    )
                );

            if (!loginResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                await _signInManager.SignOutAsync();

                return ExternalLoginFailure(
                    "Your account was created but the social login could not be linked."
                );
            }


            // -----------------------------------------------------
            // Log the user into Velora.
            // -----------------------------------------------------

            await _signInManager.SignInAsync(
                user,
                isPersistent: rememberMe
            );

            await UpdateLastLoginAsync(user.Id);
            await LogExternalLoginSuccessAsync(user, provider, "Created and signed in new Guest account");

            return RedirectToFrontend();
        }


        // ---------------------------------------------------------
        // GET CURRENT USER / SILENT SESSION CHECK
        // ---------------------------------------------------------

        [AllowAnonymous]
        [HttpGet("session")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Session()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                return Ok(new { isAuthenticated = false, user = (object?)null });
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Ok(new { isAuthenticated = false, user = (object?)null });
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return Ok(new { isAuthenticated = false, user = (object?)null });
            }

            var userPayload = await BuildAuthUserDtoAsync(user);
            return Ok(new { isAuthenticated = true, user = userPayload });
        }

        [Authorize]
        [HttpGet("me")]
        public async Task<IActionResult> Me()
        {
            var userId =
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier
                );

            if (userId is null)
            {
                return Unauthorized();
            }

            var user =
                await _userManager.FindByIdAsync(
                    userId
                );

            if (user is null)
            {
                return Unauthorized();
            }

            var userPayload = await BuildAuthUserDtoAsync(user);
            return Ok(userPayload);
        }

        private async Task<object> BuildAuthUserDtoAsync(ApplicationUser user)
        {
            var roles =
                await _userManager.GetRolesAsync(user);

            var logins =
                await _userManager.GetLoginsAsync(user);

            var hasPassword =
                await _userManager.HasPasswordAsync(user);

            var userDept = user.DepartmentId != null
                ? await _dbContext.Departments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == user.DepartmentId)
                : null;

            var linkedStaff = await _dbContext.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Include(s => s.Designation)
                .FirstOrDefaultAsync(s => s.UserId == user.Id);

            var effectiveDept = userDept ?? linkedStaff?.Department;
            var deptScope = effectiveDept != null
                ? Entities.Authorization.DepartmentScopes.Normalize(
                    !string.IsNullOrWhiteSpace(effectiveDept.ScopeKey) ? effectiveDept.ScopeKey : effectiveDept.Name)
                : null;

            return new
            {
                id = user.Id,
                fullName = user.FullName,
                email = user.Email,
                profilePictureUrl =
                    user.ProfilePictureUrl,
                hasPassword,
                roles,
                departmentId = effectiveDept?.Id,
                department = effectiveDept?.Name,
                departmentCode = effectiveDept?.Code,
                departmentScope = deptScope,
                staffId = linkedStaff?.Id,
                staffCode = linkedStaff?.StaffCode,
                designationTitle = linkedStaff?.Designation?.Title,
                providers =
                    logins
                        .Select(login => login.LoginProvider)
                        .Distinct()
                        .ToArray()
            };
        }


        // ---------------------------------------------------------
        // LOGOUT
        // ---------------------------------------------------------
        [Authorize]
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            var userEmail = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            await _signInManager.SignOutAsync();

            await _auditService.LogAsync(
                action: "Logout",
                category: "Authentication",
                entityName: "ApplicationUser",
                entityId: userId,
                details: $"User logged out",
                actorEmail: userEmail,
                actorId: userId
            );

            return Ok(new
            {
                message = "Logout successful."
            });
        }


        // ---------------------------------------------------------
        // CHANGE OR SET PASSWORD
        //
        // If the user registered or logged in via an external provider
        // and does not have a local password yet, we use AddPasswordAsync
        // (no current password needed for the first change).
        // Otherwise, we verify the current password with ChangePasswordAsync.
        // ---------------------------------------------------------
        [Authorize]
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto request)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.NewPassword))
            {
                return BadRequest(new
                {
                    message = "New password is required."
                });
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
            {
                return Unauthorized();
            }

            var hasPassword = await _userManager.HasPasswordAsync(user);
            IdentityResult result;

            if (!hasPassword)
            {
                // Social login user creating their first password
                result = await _userManager.AddPasswordAsync(user, request.NewPassword);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.CurrentPassword))
                {
                    return BadRequest(new
                    {
                        message = "Current password is required."
                    });
                }

                result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            }

            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    message = hasPassword ? "Failed to change password." : "Failed to create password.",
                    errors = result.Errors.Select(e => e.Description)
                });
            }

            // Update LastPasswordChange in UserProfile
            var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);
            if (profile is not null)
            {
                profile.LastPasswordChange = DateTime.UtcNow;
                profile.UpdatedAt = DateTime.UtcNow;
                await _dbContext.SaveChangesAsync();
            }

            await _auditService.LogAsync(
                action: hasPassword ? "ChangePassword" : "SetInitialPassword",
                category: "Security",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"User '{user.FullName}' ({user.Email}) updated their account password",
                actorEmail: user.Email,
                actorName: user.FullName,
                actorId: user.Id
            );

            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                try
                {
                    await _emailService.SendSecurityAlertAsync(
                        user.Email,
                        new SecurityAlertEmailPayload(
                            RecipientName: user.FullName,
                            AlertType: SecurityAlertType.PasswordChanged,
                            Details: hasPassword
                                ? "Your Hotel Velora account password was changed from your profile security settings."
                                : "An account password was created for your Hotel Velora profile.",
                            OccurredAtUtc: DateTime.UtcNow,
                            ActionUrl: $"{GetFrontendBaseUrl()}/profile"
                        ));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send password change security alert email to {Email}", user.Email);
                }
            }

            await _notificationDispatcher.DispatchToUserAsync(
                user.Id,
                new NotificationDispatchRequest(
                    Title: "Security Alert: Password Updated",
                    Message: hasPassword
                        ? "Your account password was just changed."
                        : "A login password was added to your account.",
                    Type: "warning",
                    Link: "/profile"
                ),
                NotificationCategory.SecurityAlerts,
                saveToDatabase: true);

            return Ok(new
            {
                message = hasPassword ? "Password changed successfully." : "Password created successfully.",
                hasPassword = true
            });
        }


        // =========================================================
        // HELPERS
        // =========================================================

        private static string? NormalizeProviderScheme(
            string provider
        )
        {
            return provider.Trim().ToLowerInvariant() switch
            {
                "google" =>
                    GoogleDefaults.AuthenticationScheme,

                "facebook" =>
                    FacebookDefaults.AuthenticationScheme,

                "linkedin" =>
                    "LinkedIn",

                "github" =>
                    "GitHub",

                _ => null
            };
        }


        private static string? GetProfilePicture(
            ClaimsPrincipal principal
        )
        {
            // -----------------------------------------------------
            // Google:
            // urn:velora:profile_picture
            //
            // LinkedIn:
            // urn:velora:profile_picture
            //
            // GitHub:
            // urn:velora:profile_picture
            // -----------------------------------------------------

            var picture =
                principal.FindFirst(
                    "urn:velora:profile_picture"
                )?.Value;

            if (!string.IsNullOrWhiteSpace(picture))
            {
                return picture;
            }


            // -----------------------------------------------------
            // Facebook
            //
            // The Facebook handler's default claim mapping doesn't
            // map the nested picture object to ClaimTypes.Picture.
            //
            // Therefore we try the standard picture claim too.
            // -----------------------------------------------------

            picture =
                principal.FindFirst(
                    "urn:facebook:picture"
                )?.Value;

            return picture;
        }


        private RedirectResult RedirectToFrontend()
        {
            return Redirect(
                $"{GetFrontendBaseUrl()}/"
            );
        }

        private RedirectResult ExternalLoginFailure(string message)
        {
            var encodedMessage = Uri.EscapeDataString(message);

            // The login UI is a modal, not a route, so return to the home page
            // and let the frontend open the modal and show the message.
            var url = $"{GetFrontendBaseUrl()}/?authError={encodedMessage}";

            return Redirect(url);
        }

        private string GetFrontendBaseUrl()
        {
            var baseUrl = _configuration["Frontend:BaseUrl"]
                ?? "http://localhost:3000";

            return baseUrl.TrimEnd('/');
        }

        private async Task LogExternalLoginSuccessAsync(
            ApplicationUser user,
            string provider,
            string contextNote)
        {
            await _auditService.LogAsync(
                action: "ExternalLoginSuccess",
                category: "Authentication",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"User '{user.FullName}' signed in with {provider} ({contextNote})",
                actorEmail: user.Email,
                actorName: user.FullName,
                actorId: user.Id
            );
        }

        private async Task UpdateLastLoginAsync(string userId)
        {
            try
            {
                var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
                if (profile is null)
                {
                    profile = new UserProfile
                    {
                        UserId = userId,
                        LastLoginAt = DateTime.UtcNow,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _dbContext.UserProfiles.Add(profile);
                }
                else
                {
                    profile.LastLoginAt = DateTime.UtcNow;
                    profile.UpdatedAt = DateTime.UtcNow;
                }
                await _dbContext.SaveChangesAsync();
            }
            catch
            {
                // Never fail user authentication if profile audit timestamp update encounters an issue
            }
        }
    }
}