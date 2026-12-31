using System.Collections.Generic;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Xunit;

namespace Isekai.Simulation.Tests;

public class LessonTests
{
    private static readonly LessonView MyTurn = new(false, true, true, InReach: false, CanApproach: true, StrikeQueued: false, CanStrike: true, Defending: false);

    [Fact]
    public void Lesson_AsksForOneGestureAtATime()
    {
        var lesson = new FightLesson();
        Assert.Equal(LessonStep.Place, lesson.Observe(MyTurn with { Preparing = true, Placed = false, PlayerTurn = false }));
        Assert.False(lesson.CanGoOn);
        Assert.Equal(LessonStep.Ready, lesson.Observe(MyTurn with { Preparing = true, PlayerTurn = false }));
        Assert.True(lesson.CanGoOn);
        Assert.Equal(LessonStep.Walk, lesson.Observe(MyTurn));
        Assert.False(lesson.CanGoOn);
        Assert.Equal(LessonStep.Strike, lesson.Observe(MyTurn with { InReach = true }));
        Assert.False(lesson.CanGoOn);
        Assert.Equal(LessonStep.Guard, lesson.Observe(MyTurn with { InReach = true, StrikeQueued = true, CanGuard = true }));
        Assert.False(lesson.CanGoOn);
        Assert.Equal(LessonStep.Validate, lesson.Observe(MyTurn with { InReach = true, StrikeQueued = true }));
        Assert.True(lesson.CanGoOn);
        Assert.Equal(LessonStep.Press, lesson.Observe(MyTurn with { PlayerTurn = false, Pressing = true }));
        Assert.Equal(LessonStep.Watch, lesson.Observe(MyTurn with { PlayerTurn = false }));
        Assert.Equal(LessonStep.Parry, lesson.Observe(MyTurn with { PlayerTurn = false, Defending = true }));
        lesson.Judge(parried: true);
        Assert.Equal(LessonStep.Finish, lesson.Observe(MyTurn));
    }

    [Fact]
    public void Lesson_GoesBack_WhenTheStrikeIsUndone()
    {
        var lesson = new FightLesson();
        lesson.Observe(MyTurn with { InReach = true, StrikeQueued = true });
        Assert.Equal(LessonStep.Strike, lesson.Observe(MyTurn with { InReach = true }));
    }

    [Fact]
    public void Lesson_NeverTrapsThePlayer()
    {
        var lesson = new FightLesson();

        // Plus de pas, ou aucune attaque en main : le tour se valide quand même.
        lesson.Observe(MyTurn with { CanApproach = false });
        Assert.True(lesson.CanGoOn);
        lesson.Observe(MyTurn with { InReach = true, CanStrike = false });
        Assert.True(lesson.CanGoOn);
        for (int i = 0; i < FightLesson.MostTries; i++)
        {
            Assert.False(lesson.IsTaught);
            lesson.Judge(parried: false);
        }

        Assert.True(lesson.IsTaught);
        Assert.False(lesson.Parried);
    }

    [Fact]
    public void LessonBook_ExplainsOnce_AndIsSaved()
    {
        var book = new LessonBook();
        Assert.True(book.Open(LessonBook.Quest));
        Assert.False(book.Open(LessonBook.Quest));
        HeroSave copy = SaveCodec.FromJson(SaveCodec.ToJson(new SaveGame { Hero = new HeroSave { Lessons = book.Capture() } }))!.Hero;
        Assert.Equal(new List<string> { LessonBook.Quest }, copy.Lessons);
        Assert.False(new LessonBook(copy.Lessons).Open(LessonBook.Quest));
    }
}
