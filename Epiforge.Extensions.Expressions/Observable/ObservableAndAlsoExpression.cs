namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableAndAlsoExpression(ExpressionObserver observer, BinaryExpression binaryExpression) :
    ObservableBinaryExpression(observer, binaryExpression)
{
    protected override void Evaluate()
    {
        var (leftFault, leftResult) = left?.Evaluation ?? (null, null);
        if (leftFault is not null)
        {
            Evaluation = (leftFault, defaultResult);
        }
        else if (!(leftResult is bool leftBool && leftBool))
        {
            Evaluation = (null, BooleanBoxes.False);
        }
        else
        {
            var (rightFault, rightResult) = EvaluationOfRightArm();
            if (rightFault is not null)
            {
                Evaluation = (rightFault, defaultResult);
            }
            else
            {
                var value = rightResult is bool rightBool && rightBool;
                Evaluation = (null, BooleanBoxes.Box(value));
            }
        }
    }
}
