using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using chatAppApi.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();



builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy
            .WithOrigins("http://localhost:5173")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

app.UseRouting();

app.UseCors("CorsPolicy");

app.MapHub<ChatHub>("/chatHub");

app.MapPost("/register", async () =>
    {
        
    }
    );



app.Run();