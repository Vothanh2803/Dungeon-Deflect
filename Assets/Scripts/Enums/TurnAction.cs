// Player actions of the planning phase that the tutorial can allow or block (PlayerTurnController.SetActionFilter).
public enum TurnAction
{
    AddCard,      // tap / drag / detail ADD a hand card into the chain
    RemoveCard,   // take a card out of the chain
    DiscardCard,  // drag a hand card onto DISCARD
    ToggleLink,   // compile link on / off
    DrawOne,      // DRAW 1
    Execute,      // EXECUTE the chain
    OpenChain,    // open the chain details (sword path)
    CloseChain,   // close them (dim / collapse button)
    ViewDetails   // only asked by the hand's dimming: the tutorial's card to hold for its details stays lit
}
