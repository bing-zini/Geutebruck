import { FormBuilder } from '@angular/forms';
import { TestSetup, sharedTestSetup } from '@geutebrueck/shared/utils-helper';
import { AIBridgeComponent } from './aibridge.component';

export async function setup(
  componentProperties?: Partial<AIBridgeComponent>
): Promise<{
  componentSetup: TestSetup<AIBridgeComponent>;
}> {
  return {
    componentSetup: await sharedTestSetup<AIBridgeComponent>(
      AIBridgeComponent,
      [AIBridgeComponent],
      [FormBuilder],
      componentProperties
    ),
  };
}
