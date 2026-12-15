namespace Esolang.Funge.Processor;

sealed partial class InstructionPointer : IFungeExecutionContext
{

    void IFungeExecutionContext.Push(int value)
    {
        OperationBudget.Charge();
        StackStack.Push(value);
    }

    int IFungeExecutionContext.Pop()
    {
        OperationBudget.Charge();
        return StackStack.Pop();
    }
    int IFungeExecutionContext.Peek() => StackStack.Peek();
    void IFungeExecutionContext.Reflect() => Delta = Delta.Reflect();
}
