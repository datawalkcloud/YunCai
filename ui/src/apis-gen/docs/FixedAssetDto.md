
# FixedAssetDto


## Properties

Name | Type
------------ | -------------
`id` | string
`code` | string
`categoryId` | string
`categoryName` | string
`categoryCode` | string
`attrText` | string
`name` | string
`model` | string
`dept` | string
`location` | string
`manager` | string
`occupant` | string
`startDate` | Date
`originValue` | number
`accumulatedDepreciation` | number
`currentPeriodDepreciation` | number
`netValue` | number
`statusText` | string
`clearedDate` | Date
`isInitial` | boolean
`method` | number
`methodText` | string
`months` | number
`residualRate` | number
`totalWorkload` | number
`workload` | number
`deptAssistItemId` | string
`projectAssistItemId` | string
`acquisitionMethod` | number
`acquisitionMethodText` | string
`vendorAssistItemId` | string
`remark` | string
`recordedAt` | Date
`chargeInCurrentPeriod` | boolean
`expenseAllocations` | [Array&lt;FixedAssetExpenseAllocationDto&gt;](FixedAssetExpenseAllocationDto.md)

## Example

```typescript
import type { FixedAssetDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "code": null,
  "categoryId": null,
  "categoryName": null,
  "categoryCode": null,
  "attrText": null,
  "name": null,
  "model": null,
  "dept": null,
  "location": null,
  "manager": null,
  "occupant": null,
  "startDate": null,
  "originValue": null,
  "accumulatedDepreciation": null,
  "currentPeriodDepreciation": null,
  "netValue": null,
  "statusText": null,
  "clearedDate": null,
  "isInitial": null,
  "method": null,
  "methodText": null,
  "months": null,
  "residualRate": null,
  "totalWorkload": null,
  "workload": null,
  "deptAssistItemId": null,
  "projectAssistItemId": null,
  "acquisitionMethod": null,
  "acquisitionMethodText": null,
  "vendorAssistItemId": null,
  "remark": null,
  "recordedAt": null,
  "chargeInCurrentPeriod": null,
  "expenseAllocations": null,
} satisfies FixedAssetDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FixedAssetDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


