using System.Text.Json;

using Api.Features.Identity.ChangePassword;
using Api.Features.Identity.ConfirmEmail;
using Api.Features.Identity.Login;
using Api.Features.Identity.RegisterUser;
using Api.Features.Identity.RequestPasswordReset;
using Api.Features.Identity.ResetPassword;
using Api.Features.Todos.CreateTodo;
using Api.Features.Todos.UpdateTodo;

using Xunit;

namespace Unit.Features.Validators;

public sealed class RequestValidatorTests
{
    [Fact]
    public void IdentityValidatorsRejectMissingRequiredValues()
    {
        AssertInvalidFields(new RegisterUser.Validator(), new RegisterUser.Request("", "", ""),
            nameof(RegisterUser.Request.Email), nameof(RegisterUser.Request.Password), nameof(RegisterUser.Request.DisplayName));
        AssertInvalidFields(new Login.Validator(), new Login.Request("", "", false),
            nameof(Login.Request.Email), nameof(Login.Request.Password));
        AssertInvalidFields(new ConfirmEmail.Validator(), new ConfirmEmail.Request(Guid.Empty, ""),
            nameof(ConfirmEmail.Request.UserId), nameof(ConfirmEmail.Request.Token));
        AssertInvalidFields(new RequestPasswordReset.Validator(), new RequestPasswordReset.Request(""),
            nameof(RequestPasswordReset.Request.Email));
        AssertInvalidFields(new ResetPassword.Validator(), new ResetPassword.Request("", "", ""),
            nameof(ResetPassword.Request.Email), nameof(ResetPassword.Request.Token), nameof(ResetPassword.Request.NewPassword));
        AssertInvalidFields(new ChangePassword.Validator(), new ChangePassword.Request("", ""),
            nameof(ChangePassword.Request.CurrentPassword), nameof(ChangePassword.Request.NewPassword));
    }

    [Fact]
    public void RegistrationAcceptsMaximumEmailAndDisplayNameLengths()
    {
        var request = new RegisterUser.Request(
            $"{new string('a', 244)}@example.com",
            "password",
            new string('n', 100));

        Assert.True(new RegisterUser.Validator().Validate(request).IsValid);
    }

    [Fact]
    public void RegistrationRejectsEmailAndDisplayNameBeyondTheirLimits()
    {
        var emailTooLong = new RegisterUser.Request(
            $"{new string('a', 245)}@example.com", "password", "Name");
        var displayNameTooLong = new RegisterUser.Request("a@example.com", "password", new string('n', 101));
        var validator = new RegisterUser.Validator();

        AssertInvalid(validator, emailTooLong, nameof(RegisterUser.Request.Email));
        AssertInvalid(validator, displayNameTooLong, nameof(RegisterUser.Request.DisplayName));
    }

    [Fact]
    public void TodoValidatorsAcceptMaximumTitleAndDescriptionLengths()
    {
        string title = new('t', 200);
        string description = new('d', 10_000);
        var create = new CreateTodo.Request(title, description, JsonDocument.Parse("\"Medium\"").RootElement.Clone());
        var update = new UpdateTodo.Request { Title = title, Description = description };

        Assert.True(new CreateTodo.Validator().Validate(create).IsValid);
        Assert.True(new UpdateTodo.Validator().Validate(update).IsValid);
    }

    [Fact]
    public void TodoValidatorsRejectMissingTitlesAndValuesBeyondFieldLimits()
    {
        var createValidator = new CreateTodo.Validator();
        var missingTitle = new CreateTodo.Request("", null, JsonDocument.Parse("\"Medium\"").RootElement.Clone());
        var longTitle = new CreateTodo.Request(new string('t', 201), null, JsonDocument.Parse("\"Medium\"").RootElement.Clone());
        var longDescription = new CreateTodo.Request("Title", new string('d', 10_001), JsonDocument.Parse("\"Medium\"").RootElement.Clone());
        var updateValidator = new UpdateTodo.Validator();
        var updateMissingTitle = new UpdateTodo.Request { Title = "" };
        var updateLongTitle = new UpdateTodo.Request { Title = new string('t', 201) };
        var updateLongDescription = new UpdateTodo.Request { Description = new string('d', 10_001) };

        AssertInvalid(createValidator, missingTitle, nameof(CreateTodo.Request.Title));
        AssertInvalid(createValidator, longTitle, nameof(CreateTodo.Request.Title));
        AssertInvalid(createValidator, longDescription, nameof(CreateTodo.Request.Description));
        AssertInvalid(updateValidator, updateMissingTitle, nameof(UpdateTodo.Request.Title));
        AssertInvalid(updateValidator, updateLongTitle, nameof(UpdateTodo.Request.Title));
        AssertInvalid(updateValidator, updateLongDescription, nameof(UpdateTodo.Request.Description));
    }

    private static void AssertInvalid<T>(FluentValidation.IValidator<T> validator, T request, string? propertyName = null)
    {
        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        if (propertyName is not null)
        {
            Assert.Contains(result.Errors, error => error.PropertyName == propertyName);
        }
    }

    private static void AssertInvalidFields<T>(
        FluentValidation.IValidator<T> validator,
        T request,
        params string[] propertyNames)
    {
        var result = validator.Validate(request);
        Assert.False(result.IsValid);
        foreach (string propertyName in propertyNames)
        {
            Assert.Contains(result.Errors, error => error.PropertyName == propertyName);
        }
    }
}
