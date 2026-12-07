using System.Windows;

namespace _1RM.View.Utils;

/****
 Mask layer controller IMaskLayerContainer MaskLayerContainerScreenBase

 Mask layer container MaskLayerController

 Mask layer,MaskLayer

 Mask layer container(window view)inherit MaskLayerContainerScreenBase, after startup, subscribe to MaskLayerController.ProcessingRingInvoke
 Use MaskLayerController.OnShowProcessingRing to control mask display for all mask-layer containers
 */

public interface IMaskLayerContainer
{
    public MaskLayer? TopLevelViewModel { get; set; }

    void OnShowProcessingRing(long layerId, Visibility visibility, string msg);
    void ShowOrHideMask(long layerId, MaskLayer? layer);
}