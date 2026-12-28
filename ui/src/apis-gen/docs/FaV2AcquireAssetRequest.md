
# FaV2AcquireAssetRequest


## Properties

Name | Type
------------ | -------------
`categoryId` | string
`name` | string
`startDate` | Date
`originValue` | number
`counterAccountId` | string
`code` | string
`model` | string
`dept` | string
`location` | string
`manager` | string
`occupant` | string
`methodOverride` | number
`monthsOverride` | number
`residualRateOverride` | number
`totalWorkload` | number
`deptAssistItemId` | string
`projectAssistItemId` | string
`acquisitionMethod` | number
`vendorAssistItemId` | string
`remark` | string
`costAccountId` | string
`accumAccountId` | string
`expenseAccountId` | string
`allocations` | [Array&lt;FaV2OpeningAllocationInput&gt;](FaV2OpeningAllocationInput.md)
`disposalAccountId` | string
`chargeInCurrentPeriod` | boolean

## Example

```typescript
import type { FaV2AcquireAssetRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "categoryId": null,
  "name": null,
  "startDate": null,
  "originValue": null,
  "counterAccountId": null,
  "code": null,
  "model": null,
  "dept": null,
  "location": null,
  "manager": null,
  "occupant": null,
  "methodOverride": null,
  "monthsOverride": null,
  "residualRateOverride": null,
  "totalWorkload": null,
  "deptAssistItemId": null,
  "projectAssistItemId": null,
  "acquisitionMethod": null,
  "vendorAssistItemId": null,
  "remark": null,
  "costAccountId": null,
  "accumAccountId": null,
  "expenseAccountId": null,
  "allocations": null,
  "disposalAccountId": null,
  "chargeInCurrentPeriod": null,
} satisfies FaV2AcquireAssetRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2AcquireAssetRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


